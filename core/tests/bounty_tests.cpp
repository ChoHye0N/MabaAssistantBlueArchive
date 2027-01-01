// SPDX-License-Identifier: AGPL-3.0-only
// SPDX-FileCopyrightText: 2026 MabaAssistantBlueArchive contributors
// tasks/bounty.json run against a small fake of the game's bounty screens: which location it opens in
// the list of five, and which stage it finds in a stage list longer than the screen.
#include <algorithm>
#include <cstdio>
#include <map>
#include <set>
#include <string>
#include <vector>

#include "fakes.h"
#include "maba/navigator.h"
#include "maba/task.h"
#include "maba/task_runner.h"
#include "test_framework.h"

namespace {

// main screen -> campaign -> location list -> stage list of a location -> stage window -> question.
// The stage list opens at its end; dragging down shows the stages above, one screen at a time.
class BountyGame : public maba_test::SceneController, public maba::IOcr {
public:
    enum : std::size_t { kMain = 0, kCampaign, kLocations, kListEnd, kListMiddle, kListTop, kStage, kQuestion };

    // `stars_in`: the part of the stage list that shows the highest stage with 3 stars, kMain for none.
    explicit BountyGame(std::size_t stars_in = kListEnd)
        : SceneController({11, 12, 13, 40, 90, 140, 16, 17}), stars_in_(stars_in) {
        const std::set<std::uint8_t> lists{40, 90, 140};
        matcher.Add("main.png", {11});
        matcher.Add("campaign_title.png", {12});
        matcher.Add("bounty_title.png", {13, 40, 90, 140, 16});
        matcher.Add("home.png", {12, 13, 40, 90, 140}, {1200, 10, 40, 30});
        matcher.Add("bounty_stage_list.png", lists);
        matcher.Add("stage_three_stars.png", stars_in == kMain ? std::set<std::uint8_t>{} : std::set<std::uint8_t>{scenes[stars_in].bgr[0]},
                    {700, 400, 20, 20});
        matcher.Add("popup_stage_info_title.png", {16});
        matcher.Add("stage_sweep_max.png", {16}, {1080, 300, 20, 20});
        matcher.Add("stage_sweep_start.png", {16}, {900, 400, 40, 20});
        matcher.Add("stage_sweep_confirm_question.png", {17});
        matcher.Add("dialog_ok_button.png", {17}, {760, 490, 40, 20});
        on_click = [this](maba::Point p, FakeController&) { Clicked(p); };
        back_to = {{kStage, stars_in_}};
    }

    bool Swipe(maba::Point from, maba::Point to, int) override {
        if (scene >= kListEnd && scene <= kListTop) {
            if (to.y > from.y && scene < kListTop) ++scene;
            if (to.y < from.y && scene > kListEnd) --scene;
            ++swipes;
        }
        return true;
    }

    std::vector<maba::OcrResult> Recognize(const maba::Frame&, const maba::Rect&, const std::string&) override {
        return {{"6/6", {}, 0.9f}};
    }

    maba_test::SceneMatcher matcher;
    int opened = 0;  // the location whose stage list was opened last
    int sweeps = 0, swipes = 0;

private:
    void Clicked(maba::Point p) {
        const auto at = [&](int x, int y) { return p.x == x && p.y == y; };
        if (at(1220, 25) && scene != kMain && scene < kStage) {
            scene = kMain;
        } else if (scene == kMain && at(1150, 600)) {
            scene = kCampaign;
        } else if (scene == kCampaign && at(740, 380)) {
            scene = kLocations;
        } else if (scene == kLocations && p.x > 655 && p.x < 1240) {
            // The rows of the list as it opens (2027-01-02); the fifth is cut off by the screen's end.
            const int rows[5][2] = {{155, 270}, {277, 392}, {400, 515}, {522, 637}, {645, 695}};
            for (int i = 0; i < 5; ++i)
                if (p.y > rows[i][0] && p.y < rows[i][1]) opened = i + 1, scene = kListEnd;
        } else if (scene == stars_in_ && at(710 + 397, 410 - 16)) {
            scene = kStage;
        } else if (scene == kStage && at(920, 410)) {
            scene = kQuestion;
        } else if (scene == kQuestion && at(780, 500)) {
            ++sweeps;
            scene = kStage;
        }
    }

    std::size_t stars_in_;
};

maba::TaskRunResult Sweep(BountyGame& game, const std::string& settings) {
    std::map<std::string, maba::PageDef> pages;
    const auto page = [&](const std::string& json) {
        const auto p = maba::ParsePage(json);
        CHECK(p.ok);
        pages[p.page.id] = p.page;
    };
    const std::string home = R"({"to": "main_menu", "click": {"template": "home.png"}})";
    page(R"({"id": "main_menu", "anchors": [{"template": "main.png"}], "transitions": [{"to": "campaign", "click": {"x": 1150, "y": 600}}]})");
    page(R"({"id": "campaign", "anchors": [{"template": "campaign_title.png"}], "transitions": [{"to": "bounty", "click": {"x": 740, "y": 380}}, )" + home + "]}");
    page(R"({"id": "bounty", "anchors": [{"template": "bounty_title.png"}], "transitions": [)" + home + "]}");
    maba_test::ManualClock clock;
    maba::PopupHandler popups(game.matcher, {}, {});
    maba::NavigatorOptions nav_options;
    nav_options.after_back = std::chrono::milliseconds{100};
    maba::Navigator nav(game, game.matcher, pages, popups, clock, nav_options);

    const auto set = maba::LoadTaskDir(std::string(MABA_SOURCE_DIR) + "/tasks");
    CHECK(set.ok);
    maba::RunnerOptions options;
    std::string error;
    if (!maba::ResolveSettings(set.tasks, R"({"bounty": )" + settings + "}", options.settings, error)) {
        std::printf("%s\n", error.c_str());
        CHECK(false);
        return {};
    }
    maba::TaskRunner runner(nav, &game, options);
    const auto task = std::find_if(set.tasks.begin(), set.tasks.end(), [](const maba::TaskSpec& t) { return t.id == "bounty"; });
    const auto r = runner.RunTask(*task);
    if (!r.message.empty()) std::printf("  bounty %s: %s\n", settings.c_str(), r.message.c_str());
    CHECK(game.scene == BountyGame::kMain);  // it always goes home
    return r;
}

}  // namespace

MABA_TEST(BountyOpensEachOfTheFiveLocations) {
    for (int location = 1; location <= 5; ++location) {
        BountyGame game;
        const auto r = Sweep(game, R"({"location": )" + std::to_string(location) + "}");
        CHECK(r.status == maba::TaskStatus::kSucceeded);
        CHECK(game.opened == location && game.sweeps == 1);
        CHECK(game.swipes == 0);  // the stage is in view: nothing to look for
    }
}

// A location cleared only in part: the list opens at its end, the stages with 3 stars are above.
MABA_TEST(BountyFindsTheHighestStageAboveTheEndOfTheList) {
    for (const std::size_t part : {BountyGame::kListMiddle, BountyGame::kListTop}) {
        BountyGame game(part);
        const auto r = Sweep(game, "{}");
        CHECK(r.status == maba::TaskStatus::kSucceeded);
        CHECK(game.sweeps == 1);
    }
}

MABA_TEST(BountyWithoutAClearedStageSweepsNothing) {
    BountyGame game(BountyGame::kMain);
    const auto r = Sweep(game, "{}");
    CHECK(r.message.find("stage not found or not cleared") != std::string::npos);
    CHECK(game.sweeps == 0 && game.swipes <= 5);
}
