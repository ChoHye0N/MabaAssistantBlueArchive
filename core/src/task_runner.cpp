// SPDX-License-Identifier: AGPL-3.0-only
// SPDX-FileCopyrightText: 2026 MabaAssistantBlueArchive contributors
#include "maba/task_runner.h"

#include "maba/screen_change.h"

#include <algorithm>
#include <cctype>
#include <cmath>
#include <cstdio>
#include <cstdlib>
#include <ctime>
#include <fstream>
#include <functional>
#include <map>
#include <set>

#include <nlohmann/json.hpp>

#include "maba/color.h"
#include "maba/ocr_text.h"
#include "maba/utf8.h"

namespace maba {

using std::chrono::milliseconds;

const char* ToString(TaskStatus status) {
    switch (status) {
        case TaskStatus::kPending: return "pending";
        case TaskStatus::kRunning: return "running";
        case TaskStatus::kSucceeded: return "succeeded";
        case TaskStatus::kFailed: return "failed";
        case TaskStatus::kSkipped: return "skipped";
        case TaskStatus::kCancelled: return "cancelled";
    }
    return "?";
}

TaskRunner::TaskRunner(Navigator& navigator, IOcr* ocr, RunnerOptions options, LogFn log)
    : nav_(navigator), ocr_(ocr), options_(std::move(options)), log_(std::move(log)) {}

void TaskRunner::Notify(const TaskRunResult& r) {
    if (options_.on_task) options_.on_task(r);
}

namespace {

constexpr int kNumberCropMargin = 16;
constexpr int kGoneLooks = 4;  // a pressed button is not recognized for a moment: that is not gone
// Looks in a row without a frame that end a task at once: a long wait on a closed game would
// otherwise run to its cap (minutes) before the run starts the game again.
constexpr int kLostLooks = 5;
constexpr int kReadNumberRetries = 3;
constexpr milliseconds kReadNumberRetryWait{1500};

// 1-based position named by a list value ("1".."99"); 0 when the value is not such a number.
int PositionOf(const std::string& value) {
    if (value.empty() || value.size() > 2 ||
        !std::all_of(value.begin(), value.end(), [](unsigned char ch) { return std::isdigit(ch) != 0; }))
        return 0;
    return std::stoi(value);
}

// Code points of a UTF-8 text, so that a Korean letter counts as one character.
std::vector<std::string> Characters(const std::string& text) {
    std::vector<std::string> out;
    for (std::size_t i = 0; i < text.size();) {
        const auto lead = static_cast<unsigned char>(text[i]);
        const std::size_t n = lead < 0x80 ? 1 : lead < 0xE0 ? 2 : lead < 0xF0 ? 3 : 4;
        out.push_back(text.substr(i, n));
        i += n;
    }
    return out;
}

// OCR misreads one letter of a known name (샬레 as 살레): same length, one character differs.
bool OneCharacterApart(const std::string& a, const std::string& b) {
    const auto x = Characters(a), y = Characters(b);
    if (x.size() != y.size() || x.size() < 4) return false;
    std::size_t different = 0;
    for (std::size_t i = 0; i < x.size(); ++i) different += x[i] != y[i];
    return different == 1;
}

WaitOptions StepWait(int timeout_ms, const std::atomic<bool>* cancel) {
    WaitOptions w;
    w.timeout = milliseconds{timeout_ms};
    w.interval = milliseconds{300};
    w.max_attempts = timeout_ms / 100 + 2;
    w.cancel = cancel;
    return w;
}

// A remembered region counts as the same when less than this share of it changed. Measured on the
// mission info window: one stage at rest changes 0 %, stages with similar names 11 % and more.
constexpr double kSameShare = 5.0;
// Two looks at a region that differ less than this: it stopped moving. A window that is still
// opening would not look like the same window at rest.
constexpr double kStillShare = 1.0;
constexpr int kStillWaitMs = 3000;

// " (best 0.87 of 0.90)": how close a template that was not found came on the last frame.
std::string BestScore(IMatcher& matcher, const Frame& frame, const TemplateRef& ref) {
    if (frame.empty()) return "";
    char text[48];
    std::snprintf(text, sizeof text, " (best %.2f of %.2f)", matcher.Find(frame, ref).score, ref.threshold);
    return text;
}

// A task summary with every "{name}" replaced by that stored number; 0 when the task never stored
// it (a counted step that never ran).
std::string FillNumbers(const std::string& text, const std::map<std::string, long long>& values) {
    std::string out;
    std::size_t at = 0;
    while (true) {
        const auto open = text.find('{', at);
        const auto close = open == std::string::npos ? open : text.find('}', open + 1);
        if (close == std::string::npos) break;
        const auto it = values.find(text.substr(open + 1, close - open - 1));
        out += text.substr(at, open - at) + std::to_string(it != values.end() ? it->second : 0);
        at = close + 1;
    }
    return out + text.substr(at);
}

TemplateRef Substitute(TemplateRef ref, const std::string& value) {
    const std::string key = "{value}";
    if (const auto pos = ref.file.find(key); pos != std::string::npos) ref.file.replace(pos, key.size(), value);
    return ref;
}

Point Offset(Point p, Point d) {
    return {std::clamp(p.x + d.x, 0, kNormWidth - 1), std::clamp(p.y + d.y, 0, kNormHeight - 1)};
}

Point Center(const Rect& r) { return {r.x + r.width / 2, r.y + r.height / 2}; }

std::string UtcNow() {
    const std::time_t t = std::time(nullptr);
    std::tm tm{};
#if defined(_WIN32)
    gmtime_s(&tm, &t);
#else
    gmtime_r(&t, &tm);
#endif
    char buf[32];
    std::strftime(buf, sizeof(buf), "%Y-%m-%dT%H:%M:%SZ", &tm);
    return buf;
}

// Merges the step's values into the JSON record at `path` (created when missing).
// History entries keep the numbers with a timestamp; the newest 1000 are kept.
bool SaveRecordUnchecked(const std::filesystem::path& path, const Step& s,
                         const TaskRunResult& result, std::string& error);

bool SaveRecord(const std::filesystem::path& path, const Step& s, const TaskRunResult& result,
                std::string& error) {
    try {
        return SaveRecordUnchecked(path, s, result, error);
    } catch (const std::exception& e) {
        error = std::string("cannot save the record: ") + e.what();
        return false;
    }
}

bool SaveRecordUnchecked(const std::filesystem::path& path, const Step& s,
                         const TaskRunResult& result, std::string& error) {
    using nlohmann::json;
    json record = json::object();
    std::error_code ec;
    if (std::filesystem::exists(path, ec)) {
        std::ifstream in(path, std::ios::binary);
        try {
            record = json::parse(in);
        } catch (const json::exception&) {
            record = json::object();  // a damaged record is rewritten
        }
        if (!record.is_object()) record = json::object();
    }
    const std::string now = UtcNow();
    record["updated"] = now;
    json entry = {{"time", now}};
    for (const auto& name : s.values) {
        if (const auto text = result.texts.find(name); text != result.texts.end()) {
            record["values"][name] = text->second;  // a name, not worth a history
            continue;
        }
        auto it = result.values.find(name);
        if (it == result.values.end()) continue;  // not read this time: keep the old value
        record["values"][name] = it->second;
        entry[name] = it->second;
    }
    if (s.history && entry.size() > 1) {
        json& history = record["history"];
        if (!history.is_array()) history = json::array();
        history.push_back(entry);
        if (history.size() > 1000) history.erase(history.begin(), history.begin() + (history.size() - 1000));
    }
    std::filesystem::create_directories(path.parent_path(), ec);
    const auto tmp = std::filesystem::path(path).concat(".tmp");
    {
        std::ofstream out(tmp, std::ios::binary | std::ios::trunc);
        if (!out) {
            error = "cannot write " + PathToUtf8(tmp);
            return false;
        }
        out << record.dump(2) << '\n';
    }
    std::filesystem::rename(tmp, path, ec);
    if (ec) {
        error = "cannot replace " + PathToUtf8(path) + ": " + ec.message();
        return false;
    }
    return true;
}

// The last run of digits and number punctuation: "tickets 5/5" -> "5/5".
std::string TrailingNumber(const std::string& text) {
    const std::string chars = "0123456789,./ ";
    std::size_t end = text.find_last_of("0123456789");
    if (end == std::string::npos) return text;
    std::size_t begin = end;
    while (begin > 0 && chars.find(text[begin - 1]) != std::string::npos) --begin;
    // A number never starts with a separator: "Lv.90" reads 90.
    while (begin < end && !std::isdigit(static_cast<unsigned char>(text[begin]))) ++begin;
    return text.substr(begin, end - begin + 1);
}

}  // namespace

struct TaskRunner::Context {
    const TaskSpec& task;
    const TaskSettings& settings;
    TaskRunResult& result;
    std::vector<int> loop_index;  // iteration of each enclosing loop, innermost last
    std::string each_value;       // current value of the innermost each
    int each_left = 0;            // its values still to run, the current one included (kShare)
    std::string error;            // why the run stopped (kFail)
    std::vector<std::string> skipped;  // optional steps that failed, for the result
    int depth = 0;
    struct Region {
        Rect roi;
        Frame frame;
    };
    std::map<std::string, Region> remembered;  // kRemember, for kSame (this run of the task only)
};

// The colour of a condition, with its area taken from roi_by_value when it has one.
long long TaskRunner::GameDay() const {
    if (options_.game_day) return options_.game_day();
    using namespace std::chrono;
    const auto since = duration_cast<seconds>(system_clock::now().time_since_epoch()).count();
    return (since - 19 * 3600) / 86400;  // a game day starts at the 19:00 UTC reset
}

static ColorSpec ColorFor(const Condition& c, const std::string& each_value, int loop_round) {
    ColorSpec spec = *c.color;
    if (!c.rois_by_loop.empty()) spec.roi = c.rois_by_loop[static_cast<std::size_t>(loop_round) % c.rois_by_loop.size()];
    const int n = PositionOf(each_value);
    if (n >= 1 && n <= static_cast<int>(c.rois_by_value.size())) spec.roi = c.rois_by_value[static_cast<std::size_t>(n - 1)];
    return spec;
}

bool TaskRunner::Holds(const Condition& c, Context& ctx) {
    switch (c.kind) {
        case ConditionKind::kSetting: {
            auto it = ctx.settings.find(c.key);
            if (it == ctx.settings.end()) return false;
            const SettingValue& v = it->second;
            switch (c.op) {
                case CompareOp::kEquals: return v.scalar == c.text;
                case CompareOp::kNotEquals: return v.scalar != c.text;
                case CompareOp::kContains:
                    return std::find(v.list.begin(), v.list.end(), c.text) != v.list.end();
                default: return false;
            }
        }
        case ConditionKind::kPresent:
        case ConditionKind::kAbsent: {
            const TemplateRef ref = Substitute(*c.templ, ctx.each_value);
            bool seen = false;
            if (c.timeout_ms > 0) {
                seen = nav_.WaitForTemplate(ref, StepWait(c.timeout_ms, options_.cancel)).has_value();
            } else {
                const Observation obs = nav_.Observe();
                seen = obs.ok && nav_.Matcher().Find(obs.frame, ref).found;
            }
            return c.kind == ConditionKind::kPresent ? seen : !seen;
        }
        case ConditionKind::kNoColor: {
            const Observation obs = nav_.Observe();
            return obs.ok && FindColorBlobs(obs.frame, ColorFor(c, ctx.each_value, ctx.loop_index.empty() ? 0 : ctx.loop_index.back()), 1).empty();
        }
        case ConditionKind::kColor: {
            bool seen = false;
            const ColorSpec spec = ColorFor(c, ctx.each_value, ctx.loop_index.empty() ? 0 : ctx.loop_index.back());
            // Several passes over the same items can ask for fewer blobs each time (outermost loop round).
            int need = c.min_count;
            if (!c.min_counts_by_outer_loop.empty()) {
                const int round = ctx.loop_index.empty() ? 0 : ctx.loop_index.front();
                need = c.min_counts_by_outer_loop[static_cast<std::size_t>(round) % c.min_counts_by_outer_loop.size()];
            }
            if (need <= 0) return true;
            WaitUntil(
                [&] {
                    const Observation obs = nav_.Observe();
                    seen = obs.ok && static_cast<int>(FindColorBlobs(obs.frame, spec, need).size()) >= need;
                    return seen;
                },
                StepWait(std::max(c.timeout_ms, 100), options_.cancel), nav_.Clock());
            return seen;
        }
        case ConditionKind::kValue: {
            auto it = ctx.result.values.find(c.key);
            if (it == ctx.result.values.end()) return false;
            const long long v = it->second;
            long long n = c.number;
            if (!c.number_setting.empty()) {
                auto s = ctx.settings.find(c.number_setting);
                if (s == ctx.settings.end()) return false;
                try {
                    n = std::stoll(s->second.scalar);
                } catch (const std::exception&) {
                    return false;
                }
            }
            switch (c.op) {
                case CompareOp::kEquals: return v == n;
                case CompareOp::kNotEquals: return v != n;
                case CompareOp::kLess: return v < n;
                case CompareOp::kLessEqual: return v <= n;
                case CompareOp::kGreater: return v > n;
                case CompareOp::kGreaterEqual: return v >= n;
                default: return false;
            }
        }
        case ConditionKind::kFirstIteration:
            return (ctx.loop_index.empty() || ctx.loop_index.back() == 0) == c.first;
        case ConditionKind::kSame: {
            const auto it = ctx.remembered.find(c.key);
            if (it == ctx.remembered.end()) return false;
            const Frame now = StillFrame(it->second.roi);
            if (now.empty()) return false;
            const double share = ChangedShare(it->second.frame, now, it->second.roi);
            Log(log_, LogLevel::kDebug,
                "'" + c.key + "' changed " + std::to_string(std::lround(share)) + " % since it was remembered");
            return share < kSameShare;
        }
    }
    return false;
}

Frame TaskRunner::StillFrame(const Rect& roi) {
    Frame last;
    WaitUntil(
        [&] {
            const Observation obs = nav_.Observe();
            if (!obs.ok) return false;
            const bool still = !last.empty() && ChangedShare(last, obs.frame, roi) < kStillShare;
            last = obs.frame;
            return still;
        },
        StepWait(kStillWaitMs, options_.cancel), nav_.Clock());
    return last;
}

bool TaskRunner::CheckPrecondition(const Step& s, Context& ctx, std::string& error) {
    if (!s.on_page.empty()) {
        bool reached = false;
        nav_.ObserveUntil([&](const Observation& o) { return o.page == s.on_page; },
                          StepWait(s.timeout_ms, options_.cancel), reached);
        if (!reached) {
            error = "not on page '" + s.on_page + "', nothing clicked";
            return false;
        }
    }
    if (s.require) {
        const TemplateRef ref = Substitute(*s.require, ctx.each_value);
        if (!nav_.WaitForTemplate(ref, StepWait(s.timeout_ms, options_.cancel))) {
            error = ref.file + " is not visible, nothing clicked" + BestScore(nav_.Matcher(), nav_.LastFrame(), ref);
            return false;
        }
    }
    return true;
}

bool TaskRunner::WaitReaction(const Frame& before, const Step& s) {
    const ReactionOptions& o = options_.reaction;
    IController& controller = nav_.Controller();
    const double needed = s.change_roi ? o.changed_share_roi : o.changed_share;
    const milliseconds timeout{s.timeout_ms};
    const auto start = nav_.Clock().Now();
    const auto attempts = timeout.count() / std::max<long long>(o.interval.count(), 1) + 1;
    for (long long i = 0; i < attempts && nav_.Clock().Now() - start < timeout; ++i) {
        if (Cancelled()) return false;
        nav_.Clock().Sleep(o.interval);
        const Frame current = controller.Screenshot();
        if (!current.empty() && ChangedShare(before, current, s.change_roi) >= needed) return true;
    }
    return false;
}

bool TaskRunner::WaitGone(const TemplateRef& ref, const Step& s) {
    int gone_looks = 0;
    const milliseconds timeout{s.timeout_ms};
    const milliseconds interval = options_.reaction.interval;
    const auto start = nav_.Clock().Now();
    const auto attempts = timeout.count() / std::max<long long>(interval.count(), 1) + 1;
    for (long long i = 0; i < attempts && nav_.Clock().Now() - start < timeout; ++i) {
        if (Cancelled()) return false;
        nav_.Clock().Sleep(interval);
        const Frame current = nav_.Controller().Screenshot();
        if (current.empty()) continue;
        gone_looks = nav_.Matcher().Find(current, ref).found ? 0 : gone_looks + 1;
        if (gone_looks >= kGoneLooks) return true;
    }
    return false;
}

void TaskRunner::Settle() {
    if (!options_.reaction.enabled) return;
    if (!nav_.WaitSettled(nav_.Settings().settle.timeout))
        Log(log_, LogLevel::kDebug, "the screen kept moving, going on");
}

// Runs `act` (a click or back press) and makes sure the screen reacted: `expect` appeared and,
// with the reaction check on, the screen changed. Retried `retries` times, because the game
// ignores input while it animates; a step that never gets a reaction fails instead of carrying
// on from the wrong screen. `expect_gone` is for buttons on a screen that keeps moving by itself,
// where a change proves nothing: a formation screen fills in its team after the button shows.
bool TaskRunner::CheckedAction(const Step& s, Context& ctx, const std::function<bool(std::string&)>& act,
                               const std::string& what, std::string& error) {
    IController& controller = nav_.Controller();
    const bool check = options_.reaction.enabled && !s.no_verify;
    std::optional<TemplateRef> expect;
    if (s.expect) expect = Substitute(*s.expect, ctx.each_value);
    std::optional<TemplateRef> gone;
    if (s.expect_gone) gone = Substitute(*s.expect_gone, ctx.each_value);
    const int extra = check || expect || gone ? s.retries : 0;
    for (int attempt = 0; attempt <= extra; ++attempt) {
        if (attempt > 0) Log(log_, LogLevel::kInfo, "no reaction to " + what + ", trying again");
        Frame before;
        bool expected_already = false;
        if (check) {
            before = controller.Screenshot();
            // Visible before the click proves nothing: then the screen has to change as well.
            if (expect && !before.empty()) expected_already = nav_.Matcher().Find(before, *expect).found;
        }
        if (!act(error)) return false;
        if (!check && !expect && !gone) return true;
        bool reacted = true;
        if (expect) reacted = nav_.WaitForTemplate(*expect, StepWait(s.timeout_ms, options_.cancel)).has_value();
        if (reacted && gone) {
            reacted = WaitGone(*gone, s);
        } else if (reacted && check && (!expect || expected_already)) {
            reacted = WaitReaction(before, s);
        }
        if (reacted) {
            Settle();
            return true;
        }
        if (Cancelled()) return false;
    }
    if (gone) {
        error = gone->file + " stayed after " + what;
    } else {
        error = expect ? expect->file + " did not appear after " + what +
                             BestScore(nav_.Matcher(), nav_.LastFrame(), *expect)
                       : "no reaction to " + what;
    }
    return false;
}

bool TaskRunner::ClickTemplate(const Step& s, Context& ctx, std::string& error) {
    IController& controller = nav_.Controller();
    const TemplateRef ref = Substitute(*s.templ, ctx.each_value);
    const auto m = nav_.WaitForTemplate(ref, StepWait(s.timeout_ms, options_.cancel));
    if (!m) {
        if (s.action == StepAction::kClickIfPresent) {
            Log(log_, LogLevel::kDebug, ref.file + " not present, skipped");
            return true;
        }
        error = ref.file + " not found" + BestScore(nav_.Matcher(), nav_.LastFrame(), ref);
        return false;
    }
    Point target = m->center;
    if (s.pick != Pick::kBest) {
        const auto all = nav_.Matcher().FindAll(nav_.LastFrame(), ref, 20);
        const MatchResult* chosen = nullptr;
        for (const auto& r : all) {
            if (!r.found) continue;
            const bool better =
                !chosen || (s.pick == Pick::kTop && r.box.y < chosen->box.y) ||
                (s.pick == Pick::kBottom && r.box.y > chosen->box.y) ||
                (s.pick == Pick::kLeft && r.box.x < chosen->box.x) ||
                (s.pick == Pick::kRight && r.box.x > chosen->box.x);
            if (better) chosen = &r;
        }
        if (chosen) target = chosen->center;
    }
    target = Offset(target, s.offset);
    return CheckedAction(
        s, ctx,
        [&](std::string& why) {
            if (controller.Click(target)) return true;
            why = Failed("click", controller);
            return false;
        },
        "clicking " + ref.file, error);
}

bool TaskRunner::ClickButton(const Step& s, Context& ctx, std::string& error) {
    IController& controller = nav_.Controller();
    std::optional<Rect> box;
    WaitUntil(
        [&] {
            const Observation obs = nav_.Observe();
            if (!obs.ok) return false;
            for (const Rect& r : FindColorBlobs(obs.frame, *s.button, 16))
                if (!box || r.width * r.height > box->width * box->height) box = r;
            return box.has_value();
        },
        StepWait(s.timeout_ms, options_.cancel), nav_.Clock());
    if (!box) {
        if (s.action == StepAction::kClickIfPresent) {
            Log(log_, LogLevel::kDebug, "button colour not present, skipped");
            return true;
        }
        error = "the button colour was not found";
        return false;
    }
    const Point target = Offset(Point{box->x + box->width / 2, box->y + box->height / 2}, s.offset);
    return CheckedAction(
        s, ctx,
        [&](std::string& why) {
            if (controller.Click(target)) return true;
            why = Failed("click", controller);
            return false;
        },
        "the button at " + std::to_string(target.x) + "," + std::to_string(target.y), error);
}

bool TaskRunner::RunStep(const Step& s, Context& ctx, std::string& error) {
    IController& controller = nav_.Controller();
    TaskRunResult& result = ctx.result;
    switch (s.action) {
        case StepAction::kGoto: {
            const NavResult r = nav_.GoTo(s.page);
            if (!r.ok) error = r.error;
            return r.ok;
        }
        case StepAction::kReturnHome: {
            const NavResult r = nav_.ReturnHome();
            if (!r.ok) error = r.error;
            return r.ok;
        }
        case StepAction::kWaitPage: {
            bool reached = false;
            nav_.ObserveUntil([&](const Observation& o) { return o.page == s.page; },
                              StepWait(s.timeout_ms, options_.cancel), reached);
            if (!reached) error = "page '" + s.page + "' did not appear";
            return reached;
        }
        case StepAction::kClick:
        case StepAction::kClickIfPresent: {
            if (!CheckPrecondition(s, ctx, error)) return false;
            if (s.templ) return ClickTemplate(s, ctx, error);
            if (s.button) return ClickButton(s, ctx, error);
            Point target;
            if (s.point) {
                target = *s.point;
            } else if (s.points_by_value) {
                // A list setting of positions ("1".."7"): the value says which point, so players can
                // pick and order them freely.
                const int n = PositionOf(ctx.each_value);
                if (n < 1 || n > static_cast<int>(s.points.size())) {
                    error = "no point for the value '" + ctx.each_value + "'";
                    return false;
                }
                target = s.points[static_cast<std::size_t>(n - 1)];
            } else {
                target = s.points[static_cast<std::size_t>(ctx.loop_index.empty() ? 0 : ctx.loop_index.back()) %
                                  s.points.size()];
            }
            target = Offset(target, s.offset);
            return CheckedAction(
                s, ctx,
                [&](std::string& why) {
                    if (controller.Click(target)) return true;
                    why = Failed("click", controller);
                    return false;
                },
                "the click at " + std::to_string(target.x) + "," + std::to_string(target.y), error);
        }
        case StepAction::kWaitTemplate: {
            const TemplateRef ref = Substitute(*s.templ, ctx.each_value);
            const auto m = nav_.WaitForTemplate(ref, StepWait(s.timeout_ms, options_.cancel));
            if (!m) error = ref.file + " did not appear" + BestScore(nav_.Matcher(), nav_.LastFrame(), ref);
            return m.has_value();
        }
        case StepAction::kBack:
            return CheckedAction(
                s, ctx,
                [&](std::string& why) {
                    if (controller.Back()) return true;
                    why = Failed("back", controller);
                    return false;
                },
                "the back key", error);
        case StepAction::kSleep:
            nav_.Clock().Sleep(milliseconds{s.sleep_ms});
            return true;
        case StepAction::kWaitStable:
            if (!nav_.WaitSettled(milliseconds{s.timeout_ms}))
                Log(log_, LogLevel::kDebug, "the screen kept moving, going on");
            return true;
        case StepAction::kRemember: {
            Frame frame = StillFrame(*s.roi);
            if (frame.empty()) {
                error = "screen capture failed";
                return false;
            }
            ctx.remembered[s.store] = {*s.roi, std::move(frame)};
            return true;
        }
        case StepAction::kReadText: {
            if (!ocr_) {
                error = "OCR is not available (start the OCR sidecar)";
                return false;
            }
            if (const Observation obs = nav_.Observe(); !obs.ok) {
                error = obs.error.empty() ? "screen capture failed" : obs.error;
                return false;
            }
            const Frame crop = controller.CaptureRegion(*s.roi);
            if (crop.empty()) {
                error = "region capture failed";
                return false;
            }
            std::string text = JoinLeftToRight(ocr_->Recognize(crop, Rect{}, options_.language));
            // A small window gives text close to the crop's edge, which the reader then misses.
            if (text.empty())
                text = JoinLeftToRight(ocr_->Recognize(AddMargin(crop, kNumberCropMargin), Rect{}, options_.language));
            if (text.empty()) {
                error = "no text in the region";
                return false;
            }
            result.texts[s.store] = text;
            Log(log_, LogLevel::kDebug, s.store + " was read");  // may be a personal name
            return true;
        }
        case StepAction::kReadNumber: {
            if (!ocr_) {
                error = "OCR is not available (start the OCR sidecar)";
                return false;
            }
            // A mission banner can cover the top bar for a few seconds: look again before giving up.
            long long value = 0;
            for (int attempt = 0;; ++attempt) {
                // Settle popups first: a result screen over the number would hide it.
                if (const Observation obs = nav_.Observe(); !obs.ok) {
                    error = obs.error.empty() ? "screen capture failed" : obs.error;
                    return false;
                }
                const Frame crop = controller.CaptureRegion(*s.roi);
                if (crop.empty()) {
                    error = "region capture failed";
                    return false;
                }
                // Numbers only: measured on 1920x1080 crops, the margin fixes them but disturbs names.
                const auto pieces = ocr_->Recognize(AddMargin(crop, kNumberCropMargin), Rect{}, options_.language);
                const std::string text = s.lenient ? TrailingNumber(JoinLeftToRight(pieces)) : JoinLeftToRight(pieces);
                // A number beyond `at_most` cannot be on the screen ("999/240" read without its
                // slash is 9991240): it counts as unreadable.
                const auto too_big = [&](long long n) { return s.at_most && n > *s.at_most; };
                bool misread = false;
                if (const auto frac = ParseFraction(text)) {
                    misread = too_big(frac->value) || too_big(frac->max);
                    if (!misread) {
                        value = frac->value;
                        result.values[s.store + "_max"] = frac->max;
                        break;
                    }
                } else if (const auto n = ParseInteger(text)) {
                    misread = too_big(*n);
                    if (!misread) {
                        value = *n;
                        break;
                    }
                }
                if (attempt >= kReadNumberRetries || Cancelled()) {
                    error = misread ? "read '" + text + "', more than " + std::to_string(*s.at_most) + " (a misread)"
                                    : "could not read a number from '" + text + "'";
                    if (!misread && !ocr_->LastError().empty()) error += ": " + ocr_->LastError();
                    return false;
                }
                if (misread) Log(log_, LogLevel::kDebug, s.store + ": '" + text + "' is too large, reading again");
                nav_.Clock().Sleep(kReadNumberRetryWait);
            }
            result.values[s.store] = value;
            Log(log_, LogLevel::kInfo, s.store + " = " + std::to_string(value));
            return true;
        }
        case StepAction::kClickColor: {
            // A blob that is still there after a click is tried once more at `retry_offset`
            // (when given), then left alone: the click did not reach its target.
            struct Spot {
                Point at;
                int tries;
            };
            std::vector<Spot> spots;
            const int max_tries = s.retry_offset ? 2 : 1;
            int clicks = 0;
            for (; clicks < s.max && !Cancelled(); ++clicks) {
                const Observation obs = nav_.Observe();
                if (!obs.ok) {
                    error = obs.error.empty() ? "screen capture failed" : obs.error;
                    return false;
                }
                Spot* target = nullptr;
                Point center;
                for (const auto& blob : FindColorBlobs(obs.frame, *s.color, 32)) {
                    center = Center(blob);
                    auto it = std::find_if(spots.begin(), spots.end(), [&](const Spot& sp) {
                        return std::abs(sp.at.x - center.x) <= 25 && std::abs(sp.at.y - center.y) <= 25;
                    });
                    if (it == spots.end()) {
                        spots.push_back({center, 0});
                        target = &spots.back();
                        break;
                    }
                    if (it->tries < max_tries) {
                        target = &*it;
                        break;
                    }
                }
                if (!target) break;
                const Point offset = target->tries == 0 ? s.offset : *s.retry_offset;
                ++target->tries;
                if (!controller.Click(Offset(center, offset))) {
                    error = Failed("click", controller);
                    return false;
                }
                if (s.sleep_ms > 0) nav_.Clock().Sleep(milliseconds{s.sleep_ms});
            }
            const auto missed = std::count_if(spots.begin(), spots.end(), [&](const Spot& sp) { return sp.tries >= max_tries && max_tries > 1; });
            Log(log_, LogLevel::kInfo, "clicked " + std::to_string(clicks) + " colour marker(s)" +
                                           (missed ? ", " + std::to_string(missed) + " needed a second try" : ""));
            return true;
        }
        case StepAction::kSave: {
            if (options_.data_dir.empty()) {
                error = "no data directory to save to";
                return false;
            }
            std::string name = s.file;
            for (const auto& [key, value] : result.values) {
                const std::string tag = "{" + key + "}";
                for (auto pos = name.find(tag); pos != std::string::npos; pos = name.find(tag))
                    name.replace(pos, tag.size(), std::to_string(value));
            }
            if (name.find('{') != std::string::npos) {
                error = "record name '" + name + "' needs a value that was not read";
                return false;
            }
            std::string why;
            if (!SaveRecord(options_.data_dir / PathFromUtf8(name), s, result, why)) {
                error = why;
                return false;
            }
            Log(log_, LogLevel::kInfo, "saved " + name);
            return true;
        }
        case StepAction::kClickText: {
            if (!ocr_) {
                error = "OCR is not available (start the OCR sidecar)";
                return false;
            }
            std::vector<std::string> wanted = s.texts;
            if (!s.text_setting.empty()) {
                auto it = ctx.settings.find(s.text_setting);
                if (it != ctx.settings.end())
                    wanted = it->second.list.empty() && !it->second.scalar.empty()
                                 ? std::vector<std::string>{it->second.scalar}  // a choice setting
                                 : it->second.list;
            }
            if (!s.text_key.empty()) {
                std::string key = s.text_key;
                if (const auto pos = key.find("{value}"); pos != std::string::npos) key.replace(pos, 7, ctx.each_value);
                auto it = options_.strings.find(key);
                if (it == options_.strings.end()) {
                    error = "no text '" + key + "' in strings/" + options_.language + ".json";
                    return false;
                }
                wanted = {it->second};
            }
            if (wanted.empty()) {
                error = "no text to look for";
                return false;
            }
            const auto normalize = [](std::string t) {
                t.erase(std::remove(t.begin(), t.end(), ' '), t.end());
                return t;
            };
            for (int page = 0; page <= s.max_scrolls && !Cancelled(); ++page) {
                if (page > 0) {
                    if (!controller.Swipe(*s.point, s.to, s.duration_ms)) {
                        error = Failed("swipe", controller);
                        return false;
                    }
                    nav_.Clock().Sleep(milliseconds{800});
                }
                if (const Observation obs = nav_.Observe(); !obs.ok) {
                    error = obs.error.empty() ? "screen capture failed" : obs.error;
                    return false;
                }
                const Frame crop = controller.CaptureRegion(*s.roi);
                if (crop.empty()) {
                    error = "region capture failed";
                    return false;
                }
                const auto pieces = ocr_->Recognize(crop, Rect{}, options_.language);
                // A misread name only counts when nothing on the screen matches exactly.
                const auto exact_anywhere = [&](const std::string& want) {
                    return std::any_of(pieces.begin(), pieces.end(), [&](const auto& p) {
                        return normalize(p.text) == normalize(want);
                    });
                };
                for (const auto& want : wanted) {
                    const bool exact = exact_anywhere(want);
                    for (const auto& p : pieces) {
                        const bool same = normalize(p.text) == normalize(want);
                        if (!same && (exact || !s.fuzzy || !OneCharacterApart(normalize(p.text), normalize(want))))
                            continue;
                        const double sx = static_cast<double>(s.roi->width) / crop.width;
                        const double sy = static_cast<double>(s.roi->height) / crop.height;
                        Point at{s.roi->x + static_cast<int>((p.box.x + p.box.width / 2.0) * sx),
                                 s.roi->y + static_cast<int>((p.box.y + p.box.height / 2.0) * sy)};
                        if (s.click_x) at.x = *s.click_x;
                        Log(log_, LogLevel::kInfo, "found '" + want + "' on page " + std::to_string(page + 1));
                        if (!controller.Click(Offset(at, s.offset))) {
                            error = Failed("click", controller);
                            return false;
                        }
                        Settle();
                        return true;
                    }
                }
            }
            error = "none of the texts was found";
            return false;
        }
        case StepAction::kWheel:
            if (!controller.Scroll(*s.point, s.notches)) {
                error = Failed("wheel", controller);
                return false;
            }
            Settle();
            return true;
        case StepAction::kSwipe:
            if (!controller.Swipe(*s.point, s.to, s.duration_ms)) {
                error = Failed("swipe", controller);
                return false;
            }
            Settle();
            return true;
        default:
            break;
    }
    error = "unknown action";
    return false;
}

TaskRunner::Flow TaskRunner::RunAction(const Step& s, Context& ctx, std::string& error) {
    switch (s.action) {
        case StepAction::kIf:
            return RunSteps(Holds(*s.when, ctx) ? s.steps : s.else_steps, ctx);
        case StepAction::kLoop: {
            int count = s.max;
            if (!s.max_setting.empty()) {
                auto it = ctx.settings.find(s.max_setting);
                count = it == ctx.settings.end() ? 0 : std::atoi(it->second.scalar.c_str());
            } else if (!s.max_value.empty()) {
                auto it = ctx.result.values.find(s.max_value);
                count = it == ctx.result.values.end() ? 0 : static_cast<int>(it->second);
            }
            count = std::clamp(count + s.max_adjust, 0, kMaxLoop);
            ctx.loop_index.push_back(0);
            Flow flow = Flow::kNext;
            for (int i = 0; i < count; ++i) {
                ctx.loop_index.back() = i;
                if (Cancelled()) {
                    flow = Flow::kCancel;
                    break;
                }
                if (s.until && Holds(*s.until, ctx)) break;
                flow = RunSteps(s.steps, ctx);
                if (flow == Flow::kBreak) {
                    flow = Flow::kNext;
                    break;
                }
                if (flow != Flow::kNext) break;
            }
            ctx.loop_index.pop_back();
            return flow;
        }
        case StepAction::kEach: {
            auto it = ctx.settings.find(s.setting);
            std::vector<std::string> values =
                it == ctx.settings.end() ? std::vector<std::string>{} : it->second.list;
            // One value a day, in turn: a plan per day (for example one sweep preset each day).
            if (auto r = ctx.settings.find(s.rotate_setting); !s.rotate_setting.empty() && r != ctx.settings.end() &&
                                                                r->second.scalar == "true" && !values.empty()) {
                const long long day = GameDay();
                const auto n = static_cast<long long>(values.size());
                values = {values[static_cast<std::size_t>(((day % n) + n) % n)]};
                Log(log_, LogLevel::kInfo, "today's value of '" + s.setting + "': " + values.front());
            }
            const std::string saved = ctx.each_value;
            const int saved_left = ctx.each_left;
            Flow flow = Flow::kNext;
            ctx.each_left = static_cast<int>(values.size()) + 1;
            for (const auto& value : values) {
                ctx.each_value = value;
                --ctx.each_left;
                for (const auto& [key, body] : s.cases) {
                    if (key == value) {
                        flow = RunSteps(body, ctx);
                        break;
                    }
                }
                if (flow == Flow::kNext && !s.steps.empty()) flow = RunSteps(s.steps, ctx);
                if (flow == Flow::kBreak) flow = Flow::kNext;  // break leaves this value only
                if (flow != Flow::kNext) break;
            }
            ctx.each_value = saved;
            ctx.each_left = saved_left;
            return flow;
        }
        case StepAction::kEnd:
            ctx.result.status = s.end_skipped ? TaskStatus::kSkipped : TaskStatus::kSucceeded;
            ctx.result.message = s.message;
            return Flow::kEnd;
        case StepAction::kFail:
            error = s.message;
            return Flow::kFail;
        case StepAction::kSubtract: {
            // A number that was never read gives no result: an unreadable reading is not a zero.
            const auto from = ctx.result.values.find(s.minuend);
            const auto less = ctx.result.values.find(s.subtrahend);
            if (from != ctx.result.values.end() && less != ctx.result.values.end())
                ctx.result.values[s.store] = std::max<long long>(from->second - less->second, 0);
            return Flow::kNext;
        }
        case StepAction::kShare: {
            // Rounded up, so the first values get the odd ones. The last value has no part: it takes
            // whatever is there (also a number that could not be read is nobody's part).
            const auto from = ctx.result.values.find(s.minuend);
            if (from != ctx.result.values.end() && ctx.each_left > 1)
                ctx.result.values[s.store] = (std::max<long long>(from->second, 0) + ctx.each_left - 1) / ctx.each_left;
            else
                ctx.result.values.erase(s.store);
            return Flow::kNext;
        }
        case StepAction::kBreak:
            // A loop left because something went wrong: "succeeded" must still say so.
            if (!s.message.empty()) {
                Log(log_, LogLevel::kWarn, ctx.task.id + ": " + s.message);
                ctx.skipped.push_back(s.message);
            }
            return Flow::kBreak;
        case StepAction::kScheduleRooms:
            return RunScheduleRooms(s, ctx, error) ? Flow::kNext : Flow::kFail;
        default:
            return RunStep(s, ctx, error) ? Flow::kNext : Flow::kFail;
    }
}

TaskRunner::Flow TaskRunner::RunSteps(const std::vector<Step>& steps, Context& ctx) {
    for (std::size_t i = 0; i < steps.size(); ++i) {
        const Step& s = steps[i];
        if (Cancelled()) return Flow::kCancel;
        if (nav_.CaptureFailures() >= kLostLooks) {
            ctx.error = "the game screen could not be captured " + std::to_string(nav_.CaptureFailures()) +
                        " times in a row (is the game closed?)";
            return Flow::kFail;
        }
        if (s.action != StepAction::kIf && s.when && !Holds(*s.when, ctx)) continue;
        Log(log_, LogLevel::kDebug,
            std::string(ToString(s.action)) + (s.templ ? " " + Substitute(*s.templ, ctx.each_value).file : "") +
                (s.page.empty() ? "" : " " + s.page));
        for (int rep = 0; rep < s.repeat; ++rep) {
            if (Cancelled()) return Flow::kCancel;
            std::string error;
            if (s.commits) ctx.result.committed = true;  // before the action: it may spend and still fail
            const Flow flow = RunAction(s, ctx, error);
            if (Cancelled()) return Flow::kCancel;
            if (flow == Flow::kFail) {
                // A nested step already described the failure; keep its description.
                const std::string where =
                    !ctx.error.empty()
                        ? ctx.error
                        : "step " + std::to_string(i + 1) + " (" + ToString(s.action) + "): " + error;
                if (s.optional) {
                    Log(log_, s.quiet ? LogLevel::kInfo : LogLevel::kWarn, ctx.task.id + ": optional " + where);
                    if (!s.quiet) ctx.skipped.push_back(where);
                    ctx.error.clear();
                    break;  // stop repeating this step, continue with the next one
                }
                ctx.error = where;
                return flow;
            }
            if (flow != Flow::kNext) return flow;
            if (!s.count.empty()) ++ctx.result.values[s.count];
            if (s.action != StepAction::kSleep && s.sleep_ms > 0 &&
                s.action != StepAction::kClickColor)
                nav_.Clock().Sleep(milliseconds{s.sleep_ms});
        }
    }
    return Flow::kNext;
}

void SetApUsed(const TaskSpec& task, TaskRunResult& result) {
    result.reports_ap_used = task.spends_ap;
    result.ap_used.reset();
    if (!task.spends_ap) return;
    if (const auto it = result.values.find("ap_used"); it != result.values.end()) result.ap_used = it->second;
    else if (!result.committed) result.ap_used = 0;
}

TaskRunResult TaskRunner::RunTask(const TaskSpec& task) {
    TaskRunResult result;
    result.id = task.id;
    // The popups the task works in are left alone only while it runs.
    struct KeepPopups {
        PopupHandler& popups;
        ~KeepPopups() { popups.SetIgnored({}); }
    } keep{nav_.Popups()};
    nav_.Popups().SetIgnored({task.keep_popups.begin(), task.keep_popups.end()});
    if (task.steps.empty()) {
        result.status = TaskStatus::kSkipped;
        result.message = "not implemented yet";
        SetApUsed(task, result);
        return result;
    }
    const auto found = options_.settings.find(task.id);
    const TaskSettings settings = found != options_.settings.end() ? found->second : DefaultSettings(task);
    Context ctx{task, settings, result};
    switch (RunSteps(task.steps, ctx)) {
        case Flow::kNext:
        case Flow::kBreak:
            result.status = TaskStatus::kSucceeded;
            break;
        case Flow::kEnd:
            break;  // status and message set by the end step
        case Flow::kFail:
            result.status = TaskStatus::kFailed;
            result.message = ctx.error;
            // The screen at the failure, like a navigation failure (saved under captures/).
            if (nav_.Options().on_failure) nav_.Options().on_failure(nav_.LastFrame(), task.id + ": " + ctx.error);
            break;
        case Flow::kCancel:
            result.status = TaskStatus::kCancelled;
            result.message = "cancelled";
            break;
    }
    // "Succeeded" must not hide a step that did nothing, like a sweep that never started.
    if (result.status == TaskStatus::kSucceeded && !ctx.skipped.empty()) {
        const std::string note = std::to_string(ctx.skipped.size()) + " step(s) did not work: " + ctx.skipped.front();
        result.message = result.message.empty() ? note : result.message + "; " + note;
    }
    // What the task did, on whichever way it ended (e.g. stages played and sweeps).
    if (!task.summary.empty() && result.status != TaskStatus::kCancelled)
        Log(log_, LogLevel::kInfo, task.id + ": " + FillNumbers(task.summary, result.values));
    SetApUsed(task, result);
    // Its own line, because a summary would print an unknown amount as 0.
    if (result.reports_ap_used && result.status != TaskStatus::kCancelled)
        Log(log_, LogLevel::kInfo,
            task.id + ": AP used " + (result.ap_used ? std::to_string(*result.ap_used) : "unknown (a reading failed)"));
    return result;
}

RunReport TaskRunner::Run(const std::vector<TaskSpec>& tasks,
                          const std::vector<std::string>& selected, bool selected_order) {
    RunReport report;
    std::vector<TaskDef> defs;
    std::map<std::string, const TaskSpec*> by_id;
    for (const auto& t : tasks) {
        defs.push_back(t.Order());
        by_id[t.id] = &t;
    }
    if (selected_order) {
        // ResolveOrder keeps the input order among tasks that are ready, so the selection goes first.
        std::vector<TaskDef> ordered;
        // A task that is not selected never runs, and the rest follows the selection: waiting for
        // it would only move its dependents behind every selected task.
        const auto is_selected = [&](const std::string& id) {
            return std::find(selected.begin(), selected.end(), id) != selected.end();
        };
        for (const auto& id : selected) {
            for (const auto& d : defs) {
                if (d.id != id) continue;
                TaskDef def = d;
                def.after.erase(std::remove_if(def.after.begin(), def.after.end(),
                                               [&](const std::string& dep) { return !is_selected(dep); }),
                                def.after.end());
                ordered.push_back(std::move(def));
            }
        }
        for (const auto& d : defs) {
            if (std::find(selected.begin(), selected.end(), d.id) == selected.end()) ordered.push_back(d);
        }
        defs = std::move(ordered);
    }
    const OrderResult order = ResolveOrder(defs);
    if (!order.ok) {
        report.error = order.error;
        return report;
    }
    const std::set<std::string> wanted(selected.begin(), selected.end());
    for (const auto& id : wanted) {
        if (!by_id.count(id)) {
            report.error = "unknown task: " + id;
            return report;
        }
    }
    // The run order of the selected tasks. Pinned tasks stand at their end of the run whatever the
    // data's order or the player's says: nothing waits for a last one and a first one waits for
    // nothing (refused when the tasks load), so moving them breaks no `after`.
    std::vector<std::string> run_order;
    for (const auto& id : order.order)
        if (wanted.count(id)) run_order.push_back(id);
    run_order = PinOrder(run_order, tasks);
    // An order the player set may put a task that gives AP behind the ones that spend it: that AP
    // waits for the next run. Only a warning; the player's order stands.
    {
        std::map<std::string, std::size_t> at;
        for (const auto& id : run_order) at.emplace(id, at.size());
        for (const auto& [id, pos] : at)
            for (const auto& later : by_id.at(id)->prefer_before)
                if (const auto it = at.find(later); it != at.end() && it->second < pos)
                    Log(log_, LogLevel::kWarn, "order: '" + id + "' runs after '" + later +
                                                   "', which usually comes later (reset the task order for the usual one)");
    }

    // Start-up screens first (title, event splash): tap through to a known page once per run.
    // A failure is only logged; the first task's return home then reports it.
    const bool any_steps = std::any_of(wanted.begin(), wanted.end(),
                                       [&](const std::string& id) { return !by_id.at(id)->steps.empty(); });
    if (options_.return_home_between_tasks && any_steps && !Cancelled()) {
        const NavResult entered = nav_.EnterGame();
        if (!entered.ok && !entered.cancelled)
            Log(log_, LogLevel::kWarn, "could not enter the game: " + entered.error);
    }

    // Selected tasks that ran and did not pass. "Not implemented" skips do not block dependents:
    // they did nothing, so the game state is as if they were not selected.
    std::set<std::string> blocked;
    std::set<std::string> held;  // skipped because a dependency did not pass
    int recoveries = 0;
    const auto recovered = [&] {
        if (!options_.recover || recoveries >= options_.max_recoveries || Cancelled()) return false;
        if (!options_.recover()) return false;
        ++recoveries;
        const NavResult entered = nav_.EnterGame();
        if (!entered.ok && !entered.cancelled) Log(log_, LogLevel::kWarn, "could not enter the game: " + entered.error);
        return true;
    };
    const auto run_one = [&](const std::string& id) {
        const TaskSpec& task = *by_id.at(id);
        TaskRunResult r;
        bool held_back = false;
        r.id = id;

        if (report.cancelled || Cancelled()) {
            report.cancelled = true;
            r.status = TaskStatus::kCancelled;
            r.message = "cancelled";
        } else {
            // A selected dependency that did not succeed blocks this task.
            for (const auto& dep : task.after) {
                if (blocked.count(dep)) {
                    held_back = true;
                    r.status = TaskStatus::kSkipped;
                    r.message = "dependency '" + dep + "' did not succeed";
                    break;
                }
            }
        }

        if (r.status == TaskStatus::kPending && task.steps.empty()) {
            r = RunTask(task);  // skipped: not implemented
        } else if (r.status == TaskStatus::kPending) {
            r.status = TaskStatus::kRunning;
            Notify(r);
            Log(log_, LogLevel::kInfo, "task '" + id + "' started");
            if (options_.return_home_between_tasks && !task.steps.empty()) {
                NavResult home = nav_.ReturnHome();
                if (!home.ok && !home.cancelled && recovered()) home = nav_.ReturnHome();
                if (!home.ok) {
                    r.status = home.cancelled ? TaskStatus::kCancelled : TaskStatus::kFailed;
                    r.message = "could not return home: " + home.error;
                }
            }
            if (r.status == TaskStatus::kRunning) r = RunTask(task);
            if (r.status == TaskStatus::kFailed && options_.return_home_between_tasks &&
                !Cancelled()) {
                // A closed game is started again now, not after the next task's way home fails.
                if (nav_.CaptureFailures() >= kLostLooks) recovered();
                const NavResult home = nav_.ReturnHome();  // recovery for the next task
                if (!home.ok) Log(log_, LogLevel::kWarn, "recovery failed: " + home.error);
            }
        }

        if (r.status == TaskStatus::kCancelled) report.cancelled = true;
        // A task may skip itself (no AP, no tickets, not implemented) and nothing after it minds;
        // dependency skips and failures fail the run.
        const bool passed = r.status == TaskStatus::kSucceeded ||
                            (r.status == TaskStatus::kSkipped && !held_back);
        if (passed) blocked.erase(id); else blocked.insert(id);
        if (held_back) held.insert(id); else held.erase(id);
        SetApUsed(task, r);  // also for a result that never reached RunTask (held back, cancelled, no way home)
        Log(log_, r.status == TaskStatus::kFailed ? LogLevel::kWarn : LogLevel::kInfo,
            "task '" + id + "' " + ToString(r.status) + (r.message.empty() ? "" : ": " + r.message));
        Notify(r);
        return r;
    };
    // A pinned task takes its second chance right after itself and stays out of the rounds below:
    // a first reading repeated after the other tasks would no longer be a reading before the run.
    const auto run_pinned = [&](Pin end) {
        for (const auto& id : run_order) {
            const TaskSpec& task = *by_id.at(id);
            if (task.pin != end) continue;
            TaskRunResult r = run_one(id);
            if (r.status == TaskStatus::kFailed && task.retry && options_.retry_failed >= 1 &&
                !report.cancelled && !Cancelled()) {
                if (r.committed) {
                    Log(log_, LogLevel::kInfo, "task '" + id + "' is not run again: it had already spent");
                } else {
                    Log(log_, LogLevel::kInfo, "task '" + id + "' runs once more");
                    r = run_one(id);
                }
            }
            report.tasks.push_back(std::move(r));
        }
    };
    run_pinned(Pin::kFirst);
    for (const auto& id : run_order) {
        if (by_id.at(id)->pin == Pin::kNone) report.tasks.push_back(run_one(id));
    }

    // Second chances, in the same order: a failed task that is safe to repeat (`retry` in its
    // file, and the failed try did not reach a step that spends), and a task that was only held
    // back, once nothing it waits for is blocked any more.
    // A failed task that may not be repeated stays failed and keeps its dependents held back.
    for (int round = 0; round < options_.retry_failed && !report.cancelled && !Cancelled(); ++round) {
        bool any = false;
        for (auto& done : report.tasks) {
            if (report.cancelled || Cancelled()) break;
            const TaskSpec& task = *by_id.at(done.id);
            if (task.pin != Pin::kNone) continue;  // had its second chance already
            bool again = done.status == TaskStatus::kFailed && task.retry && !done.committed;
            if (done.status == TaskStatus::kFailed && task.retry && done.committed)
                Log(log_, LogLevel::kInfo, "task '" + done.id + "' is not run again: it had already spent");
            if (held.count(done.id)) {
                again = std::none_of(task.after.begin(), task.after.end(),
                                     [&](const std::string& dep) { return blocked.count(dep) > 0; });
            }
            if (!again) continue;
            Log(log_, LogLevel::kInfo, "task '" + done.id + "' runs once more");
            done = run_one(done.id);
            any = true;
        }
        if (!any) break;
    }
    // Last, so the closing record includes what a repeated task did.
    run_pinned(Pin::kLast);
    report.ok = blocked.empty();
    return report;
}

// The schedule step (StepAction::kScheduleRooms): look at the chosen locations once, then run the
// best rooms. Behaviour notes: docs/notes/schedule.md.
namespace {

constexpr int kMaxLocations = 16;   // laps round the location arrow; more means the wrap was missed
constexpr int kNameMargin = 16;
constexpr milliseconds kRoomTimeout{20000};

std::string Normalize(std::string text) {
    text.erase(std::remove(text.begin(), text.end(), ' '), text.end());
    return text;
}

}  // namespace

bool TaskRunner::RunScheduleRooms(const Step& s, Context& ctx, std::string& error) {
    const ScheduleSpec& sp = *s.schedule;
    IController& controller = nav_.Controller();
    if (!ocr_) {
        error = "OCR is not available (start the OCR sidecar)";
        return false;
    }

    // Chosen locations and their names in the game language.
    std::vector<std::string> keys;
    if (auto it = ctx.settings.find(sp.locations_setting); it != ctx.settings.end()) keys = it->second.list;
    std::map<std::string, std::string> names;  // key -> name without spaces
    for (const auto& key : keys) {
        auto it = options_.strings.find(sp.name_key + key);
        if (it == options_.strings.end()) {
            error = "no text '" + sp.name_key + key + "' in strings/" + options_.language + ".json";
            return false;
        }
        names[key] = Normalize(it->second);
    }
    bool prefer = false;
    if (auto it = ctx.settings.find(sp.prefer_setting); it != ctx.settings.end()) prefer = it->second.scalar == "true";
    long long tickets = 99;
    if (auto it = ctx.result.values.find(sp.tickets); it != ctx.result.values.end()) tickets = it->second;
    if (tickets <= 0 || keys.empty()) return true;

    // The location shown: the name OCR read, matched to a chosen key ("" = not chosen).
    const auto read_location = [&](std::string& raw) -> std::string {
        const Frame crop = controller.CaptureRegion(sp.name_roi);
        raw = crop.empty() ? std::string{} : Normalize(JoinLeftToRight(ocr_->Recognize(AddMargin(crop, kNameMargin), Rect{}, options_.language)));
        for (const auto& [key, name] : names)
            if (!name.empty() && raw.find(name) != std::string::npos) return key;
        return {};
    };
    // A relationship rank-up can show up late after a lesson and swallow the arrow: popups are
    // dismissed before each press, and a location that did not change is pressed once more.
    const auto next_location = [&](const std::string& was) {
        for (int attempt = 0; attempt < 2; ++attempt) {
            nav_.Observe();
            if (!controller.Click(sp.next)) return false;
            Settle();
            std::string raw;
            const std::string key = read_location(raw);
            const std::string id = key.empty() ? raw : key;
            if (id.empty() || id != was) return true;
        }
        return true;
    };
    Step open;
    open.action = StepAction::kClick;
    open.templ = sp.open;
    open.expect = sp.list;
    open.timeout_ms = 8000;
    const auto open_list = [&](std::string& why) { return ClickTemplate(open, ctx, why); };
    Step gone;
    gone.timeout_ms = 8000;
    const auto close_list = [&]() {
        if (!nav_.Matcher().Find(controller.Screenshot(), sp.list).found) return true;
        controller.Back();
        const bool closed = WaitGone(sp.list, gone);
        Settle();
        return closed;
    };
    // The room list, shown and not covered by a window (a result, a rank-up, a reward).
    const auto list_clear = [&](const Frame& frame) {
        if (!nav_.Matcher().Find(frame, sp.list).found) return false;
        return !sp.clear || !FindColorBlobs(frame, *sp.clear, 1).empty();
    };
    // Waits until the list is uncovered. Known popups are closed while waiting (each look settles
    // them, also those that show up late); a window that is not a known popup gets a tap at a
    // harmless point, at most twice. A list that closed meanwhile is opened again. False with
    // `why` when it stays covered: the task then fails with the screen saved, so the window can
    // be added to popups/.
    const auto ready_list = [&](std::string& why) {
        bool shown = false;
        for (int round = 0; round < 3 && !Cancelled(); ++round) {
            WaitUntil([&] {
                const Observation obs = nav_.Observe();
                shown = obs.ok && list_clear(obs.frame);
                return shown;
            }, StepWait(round == 0 ? 8000 : 4000, options_.cancel), nav_.Clock());
            if (shown) return true;
            const Frame frame = controller.Screenshot();
            if (!nav_.Matcher().Find(frame, sp.list).found && !nav_.Matcher().Find(frame, sp.info).found) {
                if (open_list(why)) continue;  // the list closed: open it again
            }
            if (!sp.tap_clear || round == 2) break;
            Log(log_, LogLevel::kInfo, "schedule: the room list is covered, tapping a free spot");
            if (!controller.Click(*sp.tap_clear)) break;
            Settle();
        }
        if (Cancelled()) return false;
        why = "the room list stayed covered by a window that is not a known popup";
        return false;
    };
    struct Room {
        int lap;
        std::string key;
        std::size_t index;
        int owned;
    };
    // Rooms of the open list that exist and are not done today, in list order.
    const auto rooms_now = [&](int lap, const std::string& key, std::vector<Room>& out) {
        std::string why;
        if (!ready_list(why)) return false;
        const Observation obs = nav_.Observe();
        if (!obs.ok) return false;
        for (std::size_t i = 0; i < sp.rooms.size(); ++i) {
            ColorSpec card = sp.card;
            card.roi = sp.card_rois[i];
            if (FindColorBlobs(obs.frame, card, 1).empty()) break;  // rooms fill the list in order
            ColorSpec done = sp.done;
            done.roi = sp.done_rois[i];
            if (!FindColorBlobs(obs.frame, done, 1).empty()) continue;
            ColorSpec owned = sp.owned;
            owned.roi = sp.owned_rois[i];
            out.push_back({lap, key, i, static_cast<int>(FindColorBlobs(obs.frame, owned, 8).size())});
        }
        return true;
    };
    // Runs one room of the open list; false when its dialog did not open (nothing spent).
    std::string covered;  // set when a window that is not a known popup stays over the list
    std::vector<std::string> missed;  // planned rooms that did not open
    const auto run_room = [&](const Room& room) {
        if (!ready_list(covered)) return false;
        Step click;
        click.action = StepAction::kClick;
        click.point = sp.rooms[room.index];
        click.expect = sp.info;
        click.timeout_ms = 3000;
        click.retries = 1;
        std::string why;
        if (!CheckedAction(click, ctx, [&](std::string& w) {
                if (controller.Click(sp.rooms[room.index])) return true;
                w = Failed("click", controller);
                return false;
            }, "a room", why)) {
            Log(log_, LogLevel::kInfo, "room " + std::to_string(room.index + 1) + " did not open: " + why);
            if (nav_.Matcher().Find(controller.Screenshot(), sp.info).found) controller.Back();
            // Once more after the popups had their time: a late window may have taken the click.
            if (!ready_list(covered)) return false;
            if (!CheckedAction(click, ctx, [&](std::string& w) {
                    if (controller.Click(sp.rooms[room.index])) return true;
                    w = Failed("click", controller);
                    return false;
                }, "a room", why)) {
                if (nav_.Matcher().Find(controller.Screenshot(), sp.info).found) controller.Back();
                missed.push_back(room.key + " #" + std::to_string(room.index + 1));
                return false;
            }
        }
        Step start;
        start.action = StepAction::kClick;
        start.templ = sp.start;
        start.timeout_ms = 5000;
        start.no_verify = true;
        if (!ClickTemplate(start, ctx, why)) {
            Log(log_, LogLevel::kWarn, "the start button did not show: " + why);
            controller.Back();
            return false;
        }
        // Results and rank-up popups are dismissed while waiting; the dialog closes by itself.
        const bool done = WaitUntil(
            [&] {
                const Observation obs = nav_.Observe();
                return obs.ok && !nav_.Matcher().Find(obs.frame, sp.info).found && list_clear(obs.frame);
            },
            StepWait(static_cast<int>(kRoomTimeout.count()), options_.cancel), nav_.Clock()).ok;
        Settle();
        const Frame crop = controller.CaptureRegion(sp.ticket_roi);
        const std::string text = crop.empty() ? std::string{} : JoinLeftToRight(ocr_->Recognize(AddMargin(crop, kNameMargin), Rect{}, options_.language));
        if (const auto frac = ParseFraction(text)) {
            tickets = frac->value;
        } else {
            --tickets;  // unreadable: count it as spent
        }
        ctx.result.values[sp.tickets] = tickets;
        Log(log_, LogLevel::kInfo, "schedule: " + room.key + " room " + std::to_string(room.index + 1) + " (" +
                                       std::to_string(room.owned) + " owned), tickets " + std::to_string(tickets));
        return done;
    };

    // One lap round the locations; `visit` runs for every chosen one and may stop the lap.
    const auto lap_round = [&](const std::function<bool(int, const std::string&)>& visit) {
        std::string first, raw;
        for (int lap = 0; lap < kMaxLocations && !Cancelled(); ++lap) {
            const std::string key = read_location(raw);
            const std::string id = key.empty() ? raw : key;
            if (lap == 0) {
                first = id;
            } else if (!id.empty() && id == first) {
                return true;  // back where the lap started
            }
            if (!key.empty() && !visit(lap, key)) return true;
            if (!next_location(id)) {
                error = Failed("click", controller);
                return false;
            }
        }
        if (!Cancelled()) Log(log_, LogLevel::kWarn, "schedule: the first location never came back");
        return !Cancelled();
    };

    // By location, not by lap: a lap can count a location twice when an arrow press was missed.
    std::map<std::string, std::vector<Room>> plan;
    if (prefer) {
        std::vector<Room> seen;
        std::set<std::string> looked;
        if (!lap_round([&](int lap, const std::string& key) {
                if (!looked.insert(key).second) return true;  // already seen in this lap
                std::string why;
                if (!open_list(why)) {
                    Log(log_, LogLevel::kWarn, "schedule: the list of " + key + " did not open: " + why);
                    return true;
                }
                rooms_now(lap, key, seen);
                close_list();
                return true;
            }))
            return false;
        std::stable_sort(seen.begin(), seen.end(), [](const Room& a, const Room& b) { return a.owned > b.owned; });
        if (seen.size() > static_cast<std::size_t>(tickets)) seen.resize(static_cast<std::size_t>(tickets));
        for (const auto& room : seen) plan[room.key].push_back(room);
        std::string chosen;
        for (const auto& room : seen) chosen += " " + room.key + "#" + std::to_string(room.index + 1) + "(" + std::to_string(room.owned) + ")";
        Log(log_, LogLevel::kInfo, "schedule plan:" + (chosen.empty() ? std::string{" nothing to run"} : chosen));
        if (plan.empty()) return true;
    }

    std::size_t planned = 0;
    for (const auto& [where, rooms] : plan) planned += rooms.size();
    std::set<std::string> visited;
    const bool ran = lap_round([&](int lap, const std::string& key) {
        if (tickets <= 0) return false;
        if (!visited.insert(key).second) return true;
        if (prefer && !plan.count(key)) return true;
        std::string why;
        if (!open_list(why)) {
            Log(log_, LogLevel::kWarn, "schedule: the list of " + key + " did not open: " + why);
            return true;
        }
        std::vector<Room> rooms;
        if (prefer) {
            rooms = plan[key];
        } else {
            rooms_now(lap, key, rooms);
        }
        for (const auto& room : rooms) {
            if (tickets <= 0 || Cancelled() || !covered.empty()) break;
            run_room(room);
            if (prefer) --planned;
        }
        if (!covered.empty()) return false;  // stop the lap; reported below
        close_list();
        return tickets > 0 && (!prefer || planned > 0);
    });
    if (!covered.empty()) {
        error = "schedule: " + covered;
        return false;
    }
    if (ran && tickets > 0 && !missed.empty()) {
        // Reported in the result instead of a plain "succeeded".
        ctx.skipped.push_back("schedule: " + std::to_string(tickets) + " ticket(s) left, rooms that did not open:" +
                              [&] { std::string s; for (const auto& m : missed) s += " " + m; return s; }());
    }
    return ran;
}


}  // namespace maba
