// SPDX-License-Identifier: AGPL-3.0-only
// SPDX-FileCopyrightText: 2026 MabaAssistantBlueArchive contributors
#include "maba/navigator.h"

#include "maba/screen_change.h"

#include <algorithm>
#include <cstdio>
#include <deque>
#include <set>
#include <utility>

#include "maba/color.h"
#include "maba/detect.h"

namespace maba {

namespace {
constexpr int kMaxClears = 4;    // per GoTo: two taps at a free spot, then two back presses
constexpr int kMaxDimLooks = 8;  // per GoTo: second looks at a page that looked covered
constexpr int kMaxEntries = 2;   // per GoTo: start-up screens found on the way, entered again
// A game window that has just appeared gives no picture for a few seconds while the game starts
// (seen when Steam started the game, 2026-12-11). Entering waits this long for one.
constexpr std::chrono::milliseconds kMaxBlankStart{60000};
}  // namespace

std::vector<std::string> FindPath(const std::map<std::string, PageDef>& pages,
                                  const std::string& from, const std::string& to) {
    if (!pages.count(from) || !pages.count(to)) return {};
    if (from == to) return {from};
    std::map<std::string, std::string> parent;
    std::set<std::string> seen{from};
    std::deque<std::string> queue{from};
    while (!queue.empty()) {
        const std::string cur = queue.front();
        queue.pop_front();
        for (const auto& t : pages.at(cur).transitions) {  // file order = preference on ties
            if (!pages.count(t.to) || !seen.insert(t.to).second) continue;
            parent[t.to] = cur;
            if (t.to == to) {
                std::vector<std::string> path{to};
                for (std::string p = to; p != from;) {
                    p = parent[p];
                    path.insert(path.begin(), p);
                }
                return path;
            }
            queue.push_back(t.to);
        }
    }
    return {};
}

std::vector<std::string> ValidatePageGraph(const std::map<std::string, PageDef>& pages,
                                           const std::string& home) {
    std::vector<std::string> problems;
    if (!pages.count(home)) problems.push_back("home page '" + home + "' is not defined");
    for (const auto& [id, page] : pages) {
        for (const auto& t : page.transitions) {
            if (!pages.count(t.to))
                problems.push_back("page '" + id + "' has a transition to unknown page '" + t.to + "'");
        }
    }
    return problems;
}

Navigator::Navigator(IController& controller, IMatcher& matcher,
                     const std::map<std::string, PageDef>& pages, PopupHandler& popups,
                     IClock& clock, NavigatorOptions options, LogFn log)
    : controller_(controller),
      matcher_(matcher),
      pages_(pages),
      popups_(popups),
      clock_(clock),
      options_(std::move(options)),
      log_(std::move(log)) {}

WaitOptions Navigator::WithCancel(WaitOptions w) const {
    if (!w.cancel) w.cancel = options_.cancel;
    return w;
}

Observation Navigator::Observe() {
    Observation obs;
    if (Cancelled()) {
        obs.cancelled = true;
        obs.error = "cancelled";
        return obs;
    }
    SettleResult settle = popups_.Settle(controller_, clock_);
    obs.cancelled = settle.cancelled;
    if (!settle.cancelled) capture_failures_ = settle.frame.empty() ? capture_failures_ + 1 : 0;
    if (!settle.frame.empty()) last_frame_ = settle.frame;
    obs.frame = std::move(settle.frame);
    if (!settle.ok) {
        obs.error = settle.error;
        return obs;
    }
    obs.ok = true;
    const CurrentPage cur = DetectCurrentPage(matcher_, obs.frame, pages_);
    obs.page = cur.id;
    obs.score = cur.score;
    // Only a near miss says something (a page whose look changed a little); a title screen or a
    // movie is far from every page, and naming one would mislead.
    constexpr double kNearMiss = 0.15;
    if (const PageDetection& d = cur.closest_detection;
        cur.id.empty() && !cur.closest.empty() && d.worst_score >= d.worst_threshold - kNearMiss) {
        char score[48];
        std::snprintf(score, sizeof score, " %.2f of %.2f)", d.worst_score, d.worst_threshold);
        obs.closest = "'" + cur.closest + "' (" + d.worst_anchor + score;
    }
    return obs;
}

Observation Navigator::ObserveUntil(const std::function<bool(const Observation&)>& accept,
                                    const WaitOptions& wait, bool& accepted) {
    Observation last;
    const WaitResult r = WaitUntil(
        [&] {
            last = Observe();
            return last.ok && accept(last);
        },
        WithCancel(wait), clock_);
    accepted = r.ok;
    if (r.cancelled) {
        last.cancelled = true;
        last.error = "cancelled";
    }
    return last;
}

bool Navigator::WaitSettled(std::chrono::milliseconds timeout) {
    const SettleOptions& o = options_.settle;
    Frame previous = controller_.Screenshot();
    const auto start = clock_.Now();
    int resting = 0;
    // The attempt cap holds even if the clock misbehaves.
    const auto attempts = timeout.count() / std::max<long long>(o.interval.count(), 1) + 1;
    for (long long i = 0; i < attempts && clock_.Now() - start < timeout; ++i) {
        if (options_.cancel && options_.cancel->load()) return false;
        clock_.Sleep(o.interval);
        Frame current = controller_.Screenshot();
        if (current.empty()) return false;
        resting = !IsLoadingScreen(current) && ChangedShare(previous, current) < o.max_changed ? resting + 1 : 0;
        previous = std::move(current);
        if (resting >= o.looks) return true;
    }
    return false;
}

std::string Failed(const char* what, const IController& controller) {
    const std::string why = controller.Error();
    return std::string(what) + " failed" + (why.empty() ? "" : ": " + why);
}

NavResult Navigator::Fail(NavResult r, std::string reason) {
    r.ok = false;
    r.error = std::move(reason);
    Log(log_, r.cancelled ? LogLevel::kInfo : LogLevel::kWarn, "navigation: " + r.error);
    if (!r.cancelled && options_.on_failure) options_.on_failure(last_frame_, r.error);
    return r;
}

NavResult Navigator::GoTo(const std::string& target) {
    NavResult result;
    if (!pages_.count(target)) return Fail(result, "unknown page: " + target);
    int backs = 0;
    int clears = 0;      // taps and back presses spent on windows over a known page
    int dim_looks = 0;   // second looks at a page that looked covered
    int entries = 0;     // start-up screens entered on the way
    std::chrono::milliseconds waited{0};

    while (true) {
        bool recognized = false;
        const Observation obs = ObserveUntil(
            [](const Observation& o) { return !o.page.empty(); }, options_.detect, recognized);
        if (obs.cancelled) {
            result.cancelled = true;
            return Fail(result, "cancelled");
        }
        if (recognized) result.page = obs.page;

        // A window that is not a known popup over a known page (a notice, an expiry warning): the
        // page still matches under its dark layer, so a click meant for the page would hit the
        // window. Tap a free spot twice, then press back twice; after that go on as before. A page
        // that fades in looks dim for a moment, so the page must still be dim a moment later.
        if (recognized && clears < kMaxClears && dim_looks < kMaxDimLooks) {
            const PageDef& here = pages_.at(obs.page);
            const auto covered = [&](const Frame& frame) {
                return here.clear && here.clear_tap && FindColorBlobs(frame, *here.clear, 1).empty();
            };
            bool still = covered(obs.frame);
            if (still) {
                ++dim_looks;
                clock_.Sleep(options_.after_back);
                const Observation again = Observe();
                if (again.cancelled) {
                    result.cancelled = true;
                    return Fail(result, "cancelled");
                }
                still = again.ok && again.page == obs.page && covered(again.frame);
                if (!still) continue;  // look again from the top
            }
            if (still) {
                const bool tap = clears < kMaxClears / 2;
                Log(log_, LogLevel::kInfo, "page '" + obs.page + "' is covered by a window, " +
                                               (tap ? std::string("tapping a free spot") : std::string("pressing back")));
                if (!(tap ? controller_.Click(*here.clear_tap) : controller_.Back()))
                    return Fail(result, Failed(tap ? "click" : "back", controller_));
                ++clears;
                clock_.Sleep(options_.after_back);
                if (options_.settle.enabled) WaitSettled(options_.settle.timeout);
                continue;
            }
        }

        if (recognized && obs.page == target) {
            if (result.steps > 0) {
                clock_.Sleep(options_.after_arrive);
                if (options_.settle.enabled) WaitSettled(options_.settle.timeout);
            }
            result.ok = true;
            Log(log_, LogLevel::kDebug, "at page '" + target + "'");
            return result;
        }
        // Never back out of a battle; it ends by itself.
        const bool waiting_page = recognized && pages_.at(obs.page).wait.count() > 0;
        if (waiting_page) waited_at_ = clock_.Now();
        const bool just_left = !recognized && waited_at_ && clock_.Now() - *waited_at_ < options_.wait_grace;
        if (waiting_page || just_left) {
            if (waiting_page && waited >= pages_.at(obs.page).wait)
                return Fail(result, "still waiting for '" + obs.page + "' to end");
            if (waited.count() == 0) Log(log_, LogLevel::kInfo, "waiting for the battle to end");
            clock_.Sleep(options_.wait_interval);
            waited += options_.wait_interval;
            continue;
        }
        if (result.steps >= options_.max_steps) {
            return Fail(result, "could not reach '" + target + "' within " +
                                    std::to_string(options_.max_steps) + " steps" +
                                    (recognized ? " (stuck at '" + obs.page + "')" : ""));
        }

        // The title screen (or a notice on it) on the way: the game went back to its start, or
        // entering it failed when the run began. Back there opens the quit dialog; enter instead.
        if (!recognized && entries < kMaxEntries && !obs.frame.empty() && AtStartUpScreen(obs.frame)) {
            ++entries;
            Log(log_, LogLevel::kInfo, "start-up screen on the way to '" + target + "', entering the game");
            const NavResult entered = EnterGame();
            if (entered.cancelled) {
                result.cancelled = true;
                return Fail(result, "cancelled");
            }
            if (!entered.ok) {
                result.error = "could not enter the game: " + entered.error;  // EnterGame logged it
                return result;
            }
            continue;
        }

        // Unknown screen, or no route from here: step back and look again.
        const std::vector<std::string> path =
            recognized ? FindPath(pages_, obs.page, target) : std::vector<std::string>{};
        if (path.size() < 2) {
            const std::string closest = obs.closest.empty() ? "" : ", closest " + obs.closest;
            if (backs >= options_.max_back_presses) {
                std::string why = recognized ? "no route from '" + obs.page + "' to '" + target + "'"
                                             : "screen not recognized" + closest;
                if (!obs.error.empty()) why += " (" + obs.error + ")";
                return Fail(result, why + " after " + std::to_string(backs) + " back presses");
            }
            Log(log_, LogLevel::kInfo,
                recognized ? "no route from '" + obs.page + "', pressing back"
                           : "unknown screen" + closest + ", pressing back");
            if (!recognized && options_.on_unknown) options_.on_unknown(obs.frame);
            if (!controller_.Back()) return Fail(result, Failed("back", controller_));
            ++backs;
            ++result.steps;
            clock_.Sleep(options_.after_back);
            continue;
        }

        const std::string& next = path[1];
        const Transition* t = pages_.at(obs.page).FindTransition(next);
        Point click;
        if (t->click_template) {
            const MatchResult m = matcher_.Find(obs.frame, *t->click_template);
            if (!m.found) {
                // Often an animation still running: spend a step and look again.
                char score[48];
                std::snprintf(score, sizeof score, " (best %.2f of %.2f)", m.score, t->click_template->threshold);
                Log(log_, LogLevel::kInfo, "transition target " + t->click_template->file +
                                               " not visible on '" + obs.page + "'" + score);
                ++result.steps;
                clock_.Sleep(options_.detect.interval);
                continue;
            }
            click = m.center;
        } else {
            click = *t->click_point;
        }
        Log(log_, LogLevel::kInfo, "'" + obs.page + "' -> '" + next + "'");
        if (!controller_.Click(click)) return Fail(result, Failed("click", controller_));
        ++result.steps;

        const std::string from = obs.page;
        bool moved = false;
        const Observation after = ObserveUntil(
            [&](const Observation& o) { return !o.page.empty() && o.page != from; },
            options_.arrive, moved);
        if (after.cancelled) {
            result.cancelled = true;
            return Fail(result, "cancelled");
        }
        if (moved && after.page != next)
            Log(log_, LogLevel::kInfo, "expected '" + next + "', got '" + after.page + "'");
        // Not moved: the loop re-detects and retries within the step budget.
    }
}

bool Navigator::AtStartUpScreen(const Frame& frame) {
    const auto home = pages_.find(options_.home);
    if (home == pages_.end() || !home->second.enter) return false;
    const auto& screens = home->second.enter->screens;
    return std::any_of(screens.begin(), screens.end(),
                       [&](const EnterTap& s) { return matcher_.Find(frame, s.when).found; });
}

NavResult Navigator::EnterGame() {
    NavResult result;
    const auto home = pages_.find(options_.home);
    if (home == pages_.end() || !home->second.enter) {
        result.ok = true;
        return result;
    }
    const EnterSpec& enter = *home->second.enter;
    std::string last_error;
    std::chrono::milliseconds loading{0};  // time spent on loading screens, outside the tap count
    bool loading_logged = false;
    Frame tapped_on;          // the screen of the last tap
    bool still_tapped = false;  // the last tap was the one for an unchanged screen
    std::optional<std::chrono::milliseconds> blank_since;  // the window gave no picture since then

    while (true) {
        bool recognized = false;
        const Observation obs = ObserveUntil(
            [](const Observation& o) { return !o.page.empty(); }, options_.detect, recognized);
        if (obs.cancelled) {
            result.cancelled = true;
            return Fail(result, "cancelled");
        }
        if (recognized) {
            result.ok = true;
            result.page = obs.page;
            if (result.steps > 0)
                Log(log_, LogLevel::kInfo, "entered the game at '" + obs.page + "' after " +
                                               std::to_string(result.steps) + " taps");
            return result;
        }
        if (obs.frame.empty()) {
            if (!blank_since) {
                blank_since = clock_.Now();
                Log(log_, LogLevel::kInfo, "no picture from the game window yet, waiting");
            } else if (clock_.Now() - *blank_since >= kMaxBlankStart) {
                return Fail(result, "capture failed" + (obs.error.empty() ? "" : " (" + obs.error + ")") +
                                        " for " + std::to_string(kMaxBlankStart.count() / 1000) + " s");
            }
            clock_.Sleep(enter.interval);
            continue;
        }
        blank_since.reset();
        if (result.steps >= enter.max_taps)
            return Fail(result, "no known page after " + std::to_string(enter.max_taps) + " taps" +
                                    (last_error.empty() ? "" : " (" + last_error + ")"));

        const bool is_loading = std::any_of(enter.loading.begin(), enter.loading.end(),
                                            [&](const TemplateRef& ref) { return matcher_.Find(obs.frame, ref).found; });
        if (is_loading) {
            if (loading >= enter.max_loading)
                return Fail(result, "still loading after " + std::to_string(loading.count() / 1000) + " s");
            if (!loading_logged) Log(log_, LogLevel::kInfo, "the game is loading, waiting");
            loading_logged = true;
            clock_.Sleep(enter.interval);
            loading += enter.interval;
            continue;
        }
        loading_logged = false;

        Point tap = enter.tap;
        std::string where = "start-up screen";
        bool known_screen = false;
        for (const EnterTap& screen : enter.screens) {
            if (matcher_.Find(obs.frame, screen.when).found) {
                tap = screen.tap;
                where = "start-up screen (" + screen.when.file + ")";
                known_screen = true;
                break;
            }
        }
        // The last tap changed nothing: something it cannot reach (a window) may be in the way.
        const bool unchanged = !tapped_on.empty() && ChangedShare(tapped_on, obs.frame) < options_.settle.max_changed;
        still_tapped = enter.still_tap && !known_screen && unchanged && !still_tapped;
        if (still_tapped) {
            tap = *enter.still_tap;
            where += " (unchanged)";
        }
        tapped_on = obs.frame;
        Log(log_, LogLevel::kInfo, where + ", tapping");
        // A game that is still loading does not answer for a while and refuses input then. Such a
        // tap counts like one that changed nothing: the next round tries again, up to the cap.
        if (!controller_.Click(tap)) {
            last_error = Failed("click", controller_);
            Log(log_, LogLevel::kInfo, "the tap was refused (" + last_error + "), trying again");
        }
        ++result.steps;
        clock_.Sleep(enter.interval);
    }
}

std::optional<MatchResult> Navigator::WaitForTemplate(const TemplateRef& ref,
                                                      const WaitOptions& wait) {
    MatchResult found;
    const WaitResult r = WaitUntil(
        [&] {
            const Observation obs = Observe();
            if (!obs.ok) return false;
            found = matcher_.Find(obs.frame, ref);
            return found.found;
        },
        WithCancel(wait), clock_);
    if (!r.ok) return std::nullopt;
    return found;
}

}  // namespace maba
