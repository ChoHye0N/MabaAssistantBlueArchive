// SPDX-License-Identifier: AGPL-3.0-only
// SPDX-FileCopyrightText: 2026 MabaAssistantBlueArchive contributors
// tasks/scrimmage.json run against a small fake of the game's scrimmage screens: what it sweeps where,
// and what it reports, for each choice of academies and count.
#include <algorithm>
#include <cstdio>
#include <map>
#include <memory>
#include <set>
#include <string>
#include <utility>
#include <vector>

#include "fakes.h"
#include "maba/navigator.h"
#include "maba/task.h"
#include "maba/task_runner.h"
#include "test_framework.h"

namespace {

// main screen -> campaign -> academy list -> stage list of an academy -> stage window -> question.
class ScrimmageGame : public maba_test::SceneController, public maba::IOcr {
public:
    enum : std::size_t { kMain = 0, kCampaign, kAcademies, kStages, kStagesNoStars, kStage, kQuestion, kOther };

    ScrimmageGame() : SceneController({11, 12, 13, 14, 15, 16, 17, 18}) {
        Add("main.png", {11});
        Add("campaign_title.png", {12});
        Add("scrimmage_title.png", {13, 14, 15, 16});
        Add("home.png", {12, 13, 14, 15}, {1200, 10, 40, 30});
        Add("bounty_stage_list.png", {14, 15});
        Add("stage_three_stars.png", {14}, {700, 400, 20, 20});
        Add("popup_stage_info_title.png", {16});
        Add("stage_sweep_max.png", {16}, {1080, 300, 20, 20});
        Add("stage_sweep_plus.png", {16}, {1010, 300, 20, 20});
        Add("stage_sweep_start.png", {16}, {900, 400, 40, 20});
        Add("stage_sweep_confirm_question.png", {17});
        Add("dialog_ok_button.png", {17}, {760, 490, 40, 20});
        on_click = [this](maba::Point p, FakeController&) { Clicked(p); };
        back_to = {{kAcademies, kCampaign}, {kStages, kAcademies}, {kStagesNoStars, kAcademies}, {kOther, kStage}};
    }

    void Add(const std::string& file, std::set<std::uint8_t> in, maba::Rect box = {10, 10, 20, 20}) {
        matcher.Add(file, std::move(in), box);
    }

    bool Back() override {
        if (scene == kStage) {  // the window closes over the list it was opened from
            ++backs;
            scene = kStages;
            return true;
        }
        return SceneController::Back();
    }

    // The native size of a crop tells which number is asked for.
    std::vector<maba::OcrResult> Recognize(const maba::Frame& frame, const maba::Rect&, const std::string&) override {
        if (frame.width > 200) return {{tickets_readable ? "owned " + std::to_string(tickets) + "/6" : "-", {}, 0.9f}};
        return {{std::to_string(ap) + "/240", {}, 0.9f}};
    }

    maba_test::SceneMatcher matcher;
    int tickets = 6, ap = 200;
    bool tickets_readable = true;
    std::set<int> no_stars;                    // academies without a stage that can be swept
    std::vector<std::pair<int, int>> sweeps;   // academy, number of sweeps
    std::vector<int> opened;                   // academies whose list was opened

private:
    void Clicked(maba::Point p) {
        const auto at = [&](int x, int y) { return p.x == x && p.y == y; };
        switch (scene) {
            case kMain:
                if (at(1150, 600)) scene = kCampaign;
                break;
            case kCampaign:
                if (at(710, 600)) scene = kAcademies;
                break;
            case kAcademies:
                if (p.x == 1000 && (p.y == 190 || p.y == 300 || p.y == 410)) {
                    academy_ = (p.y - 190) / 110 + 1;
                    opened.push_back(academy_);
                    scene = no_stars.count(academy_) ? kStagesNoStars : kStages;
                }
                break;
            case kStages:
                if (at(710 + 397, 410 - 16)) {
                    scene = kStage;
                    runs_ = 1;
                }
                break;
            case kStage:
                if (at(1090, 310)) runs_ = std::max(std::min(tickets, ap / 15), 1);
                if (at(1020, 310)) runs_ = std::min(runs_ + 1, std::max(tickets, 1));
                if (at(920, 410)) scene = tickets >= runs_ && ap >= runs_ * 15 ? kQuestion : kOther;
                break;
            case kQuestion:
                if (at(780, 500)) {
                    tickets -= runs_;
                    ap -= runs_ * 15;
                    sweeps.emplace_back(academy_, runs_);
                    scene = kStage;
                }
                break;
            default:
                break;
        }
        if (at(1220, 25) && scene != kMain && scene < kStage) scene = kMain;
    }

    int academy_ = 0, runs_ = 1;
};

maba::TaskRunResult Sweep(ScrimmageGame& game, const std::string& settings) {
    std::map<std::string, maba::PageDef> pages;
    const auto page = [&](const std::string& json) {
        const auto p = maba::ParsePage(json);
        CHECK(p.ok);
        pages[p.page.id] = p.page;
    };
    const std::string home = R"({"to": "main_menu", "click": {"template": "home.png"}})";
    page(R"({"id": "main_menu", "anchors": [{"template": "main.png"}], "transitions": [{"to": "campaign", "click": {"x": 1150, "y": 600}}]})");
    page(R"({"id": "campaign", "anchors": [{"template": "campaign_title.png"}], "transitions": [{"to": "scrimmage", "click": {"x": 710, "y": 600}}, )" + home + "]}");
    page(R"({"id": "scrimmage", "anchors": [{"template": "scrimmage_title.png"}], "transitions": [)" + home + "]}");
    maba_test::ManualClock clock;
    maba::PopupHandler popups(game.matcher, {}, {});
    maba::NavigatorOptions nav_options;
    nav_options.after_back = std::chrono::milliseconds{100};
    maba::Navigator nav(game, game.matcher, pages, popups, clock, nav_options);

    const auto set = maba::LoadTaskDir(std::string(MABA_SOURCE_DIR) + "/tasks");
    CHECK(set.ok);
    maba::RunnerOptions options;
    std::string error;
    if (!maba::ResolveSettings(set.tasks, R"({"scrimmage": )" + settings + "}", options.settings, error)) {
        std::printf("%s\n", error.c_str());
        CHECK(false);
        return {};
    }
    maba::TaskRunner runner(nav, &game, options);
    const auto task = std::find_if(set.tasks.begin(), set.tasks.end(), [](const maba::TaskSpec& t) { return t.id == "scrimmage"; });
    const auto r = runner.RunTask(*task);
    if (!r.message.empty()) std::printf("  scrimmage %s: %s\n", settings.c_str(), r.message.c_str());
    CHECK(game.scene == ScrimmageGame::kMain);  // it always goes home
    return r;
}

using Sweeps = std::vector<std::pair<int, int>>;

}  // namespace

MABA_TEST(ScrimmageSweepsOneAcademyWithEveryTicket) {
    ScrimmageGame game;
    const auto r = Sweep(game, "{}");
    CHECK(r.status == maba::TaskStatus::kSucceeded && r.message.empty());
    CHECK((game.sweeps == Sweeps{{1, 6}}));
    CHECK(r.ap_used && *r.ap_used == 90);
}

MABA_TEST(ScrimmageSharesTheTicketsBetweenTheChosenAcademies) {
    ScrimmageGame two;
    two.tickets = 5;
    const auto r = Sweep(two, R"({"academies": ["1", "3"]})");
    CHECK(r.status == maba::TaskStatus::kSucceeded && r.message.empty());
    CHECK((two.sweeps == Sweeps{{1, 3}, {3, 2}}));
    CHECK(r.ap_used && *r.ap_used == 75);
    ScrimmageGame three;
    Sweep(three, R"({"academies": ["1", "2", "3"]})");
    CHECK((three.sweeps == Sweeps{{1, 2}, {2, 2}, {3, 2}}));
}

MABA_TEST(ScrimmageTakesAFixedCountPerAcademyWhileTicketsLast) {
    ScrimmageGame game;
    game.tickets = 5;
    Sweep(game, R"({"academies": ["1", "2", "3"], "sweep_runs": 2})");
    CHECK((game.sweeps == Sweeps{{1, 2}, {2, 2}, {3, 1}}));
    ScrimmageGame one;
    one.tickets = 1;
    const auto r = Sweep(one, R"({"academies": ["2", "3"]})");
    CHECK(r.status == maba::TaskStatus::kSucceeded);
    CHECK((one.sweeps == Sweeps{{2, 1}}) && one.opened == std::vector<int>{2});  // no ticket is left for the other
}

MABA_TEST(ScrimmagePassesTheTicketsOfAnAcademyWithoutAStageOn) {
    ScrimmageGame game;
    game.no_stars = {1};
    const auto r = Sweep(game, R"({"academies": ["1", "2"]})");
    CHECK(r.status == maba::TaskStatus::kSucceeded);
    CHECK(r.message.find("stage not found or not cleared") != std::string::npos);
    CHECK((game.sweeps == Sweeps{{2, 6}}));
    ScrimmageGame none;
    none.no_stars = {1, 2};
    CHECK(r.message.rfind("1 step(s)", 0) == 0);  // said once, in plain words
    const auto skipped = Sweep(none, R"({"academies": ["1", "2"]})");
    CHECK(skipped.status == maba::TaskStatus::kSkipped && none.sweeps.empty());
    CHECK(skipped.ap_used && *skipped.ap_used == 0);
}

MABA_TEST(ScrimmageEndsWithoutTicketsApOrAcademies) {
    ScrimmageGame game;
    game.tickets = 0;
    CHECK(Sweep(game, "{}").status == maba::TaskStatus::kSucceeded && game.opened.empty());
    ScrimmageGame tired;
    tired.ap = 19;
    CHECK(Sweep(tired, "{}").status == maba::TaskStatus::kSkipped && tired.opened.empty());
    ScrimmageGame nobody;
    CHECK(Sweep(nobody, R"({"academies": []})").status == maba::TaskStatus::kSkipped && nobody.opened.empty());
}

// Tickets that cannot be read: MAX in the first academy, and a dialog that is not the sweep question
// (a ticket purchase) is closed with back.
MABA_TEST(ScrimmageWithUnreadableTicketsBuysNothing) {
    ScrimmageGame game;
    game.tickets_readable = false;
    const auto r = Sweep(game, R"({"academies": ["1", "2"]})");
    CHECK(r.status == maba::TaskStatus::kSucceeded);
    CHECK((game.sweeps == Sweeps{{1, 6}}) && game.opened == (std::vector<int>{1, 2}));
}
