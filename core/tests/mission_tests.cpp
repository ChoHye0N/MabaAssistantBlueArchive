// SPDX-License-Identifier: AGPL-3.0-only
// SPDX-FileCopyrightText: 2026 MabaAssistantBlueArchive contributors
// tasks/spend_mission.json run against a small fake of the game's batch sweep window: which presets it
// sweeps how often, what it reports, and that it touches nothing else on the mission page.
#include <algorithm>
#include <cstdio>
#include <map>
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

// main screen -> campaign -> mission page -> batch sweep window -> its question.
class MissionGame : public maba_test::SceneController, public maba::IOcr {
public:
    enum : std::size_t { kMain = 0, kCampaign, kMission, kBatch, kQuestion };

    MissionGame() : SceneController({11, 12, 13, 14, 15}) {
        matcher.Add("main.png", {11}, {10, 10, 20, 20});
        matcher.Add("campaign_title.png", {12}, {10, 10, 20, 20});
        matcher.Add("mission_area_title.png", {13}, {10, 10, 20, 20});
        matcher.Add("home.png", {12, 13}, {1200, 10, 40, 30});
        matcher.Add("mission_batch_title.png", {14}, {10, 10, 20, 20});
        matcher.Add("mission_batch_confirm_title.png", {15}, {10, 10, 20, 20});
        on_click = [this](maba::Point p, FakeController&) { Clicked(p); };
    }

    // The badge on the missions card of the campaign hub.
    void StartCampaign() { Paint(kCampaign, 806, 122, 80, 24, {255, 80, 255}); }

    std::vector<maba::OcrResult> Recognize(const maba::Frame&, const maba::Rect&, const std::string&) override {
        return {{std::to_string(ap) + "/240", {}, 0.9f}};
    }

    maba_test::SceneMatcher matcher;
    int ap = 200;
    std::set<int> grey;                       // presets that are empty or have no runs left
    std::vector<std::pair<int, int>> sweeps;  // preset, runs per stage
    bool mission_opened = false, window_opened = false;
    int other_clicks = 0;                     // on the mission page, besides the window's button and home

private:
    struct Bgr { std::uint8_t b, g, r; };

    void Paint(std::size_t scene_index, int x0, int y0, int w, int h, Bgr c) {
        maba::Frame& f = scenes[scene_index];
        for (int y = y0; y < y0 + h; ++y)
            for (int x = x0; x < x0 + w; ++x) {
                const std::size_t at = (static_cast<std::size_t>(y) * f.width + x) * 3;
                f.bgr[at] = c.b, f.bgr[at + 1] = c.g, f.bgr[at + 2] = c.r;
            }
    }

    void Choose(int preset) {
        preset_ = preset;
        runs_ = 1;
        for (int i = 1; i <= 7; ++i)
            Paint(kBatch, 93 + 159 * (i - 1), 150, 60, 26, i == preset ? Bgr{100, 50, 30} : Bgr{240, 240, 240});
        Paint(kBatch, 1040, 565, 150, 60, grey.count(preset) ? Bgr{200, 200, 200} : Bgr{0, 200, 255});
    }

    void Clicked(maba::Point p) {
        const auto at = [&](int x, int y) { return p.x == x && p.y == y; };
        if (scene == kMain) {
            if (at(1150, 600)) scene = kCampaign;
        } else if (scene == kCampaign) {
            if (at(830, 210)) scene = kMission, mission_opened = true;
            if (at(1220, 25)) scene = kMain;
        } else if (scene == kMission) {
            if (at(535, 588)) {
                scene = kBatch;
                window_opened = true;
                Choose(7);  // the game opens the window on some preset, not on the wanted one
            } else if (at(1220, 25)) {
                scene = kMain;
            } else {
                ++other_clicks;
            }
        } else if (scene == kBatch) {
            if (p.y == 163) Choose((p.x - 123) / 159 + 1);
            if (at(530, 591)) runs_ = 1;
            if (at(751, 592)) runs_ = std::min(runs_ + 1, 3);
            if (at(818, 592)) runs_ = 3;
            if (at(1112, 592) && !grey.count(preset_)) scene = kQuestion;
            if (at(1221, 99)) scene = kMission;
        } else if (scene == kQuestion && at(767, 585)) {
            ap -= 20 * runs_;
            sweeps.emplace_back(preset_, runs_);
            scene = kBatch;
        }
    }

    int preset_ = 0, runs_ = 1;
};

maba::TaskRunResult Sweep(MissionGame& game, const std::string& settings) {
    std::map<std::string, maba::PageDef> pages;
    const auto page = [&](const std::string& json) {
        const auto p = maba::ParsePage(json);
        CHECK(p.ok);
        pages[p.page.id] = p.page;
    };
    const std::string home = R"({"to": "main_menu", "click": {"template": "home.png"}})";
    page(R"({"id": "main_menu", "anchors": [{"template": "main.png"}], "transitions": [{"to": "campaign", "click": {"x": 1150, "y": 600}}]})");
    page(R"({"id": "campaign", "anchors": [{"template": "campaign_title.png"}], "transitions": [{"to": "mission_area", "click": {"x": 830, "y": 210}}, )" + home + "]}");
    page(R"({"id": "mission_area", "anchors": [{"template": "mission_area_title.png"}], "transitions": [)" + home + "]}");
    maba_test::ManualClock clock;
    maba::PopupHandler popups(game.matcher, {}, {});
    maba::Navigator nav(game, game.matcher, pages, popups, clock, {});

    const auto set = maba::LoadTaskDir(std::string(MABA_SOURCE_DIR) + "/tasks");
    CHECK(set.ok);
    maba::RunnerOptions options;
    std::string error;
    if (!maba::ResolveSettings(set.tasks, R"({"spend_mission": )" + settings + "}", options.settings, error)) {
        std::printf("%s\n", error.c_str());
        CHECK(false);
        return {};
    }
    maba::TaskRunner runner(nav, &game, options);
    const auto task = std::find_if(set.tasks.begin(), set.tasks.end(), [](const maba::TaskSpec& t) { return t.id == "spend_mission"; });
    const auto r = runner.RunTask(*task);
    if (!r.message.empty()) std::printf("  mission %s: %s\n", settings.c_str(), r.message.c_str());
    CHECK(game.scene == MissionGame::kMain);  // it always goes home
    CHECK(game.other_clicks == 0);            // no stage, area or difficulty is chosen on the page
    return r;
}

using Sweeps = std::vector<std::pair<int, int>>;

}  // namespace

MABA_TEST(MissionSweepsTheChosenPresetsInOrder) {
    MissionGame game;
    const auto r = Sweep(game, R"({"batch_presets": ["1", "3"], "batch_runs": 2})");
    CHECK(r.status == maba::TaskStatus::kSucceeded && r.message.empty());
    CHECK((game.sweeps == Sweeps{{1, 2}, {3, 2}}));
    CHECK(r.ap_used && *r.ap_used == 80);
    MissionGame most;
    Sweep(most, R"({"batch_presets": ["2"]})");
    CHECK((most.sweeps == Sweeps{{2, 3}}));
}

MABA_TEST(MissionTakesOnePresetADayWhenTheyTakeTurns) {
    MissionGame game;
    const auto r = Sweep(game, R"({"batch_presets": ["1", "3"], "batch_rotate": true, "batch_runs": 1})");
    CHECK(r.status == maba::TaskStatus::kSucceeded);
    CHECK(game.sweeps.size() == 1);
}

MABA_TEST(MissionPassesAPresetThatCannotBeSwept) {
    MissionGame game;
    game.grey = {1};
    const auto r = Sweep(game, R"({"batch_presets": ["1", "2"], "batch_runs": 1})");
    CHECK(r.status == maba::TaskStatus::kSucceeded);
    CHECK((game.sweeps == Sweeps{{2, 1}}));
    MissionGame none;
    none.grey = {1};
    const auto skipped = Sweep(none, R"({"batch_presets": ["1"]})");
    CHECK(skipped.status == maba::TaskStatus::kSkipped && skipped.message == "nothing to sweep here");
    CHECK(none.sweeps.empty() && skipped.ap_used && *skipped.ap_used == 0);
}

MABA_TEST(MissionDoesNothingWithoutAPresetOrAp) {
    MissionGame game;
    const auto r = Sweep(game, "{}");
    CHECK(r.status == maba::TaskStatus::kSkipped && r.message == "nothing to sweep here");
    CHECK(game.sweeps.empty() && !game.window_opened);
    MissionGame poor;
    poor.ap = 19;
    const auto short_of = Sweep(poor, R"({"batch_presets": ["1"]})");
    CHECK(short_of.status == maba::TaskStatus::kSkipped && short_of.message == "not enough AP");
    CHECK(poor.sweeps.empty());
}

// The mission page shows its tag only on the tab the campaign is for, and it opens on the last used
// tab. The card on the campaign hub has the badge for either.
MABA_TEST(MissionReadsTheCampaignFromTheHub) {
    const std::string only = R"({"batch_presets": ["1"], "batch_runs": 1, "only_campaign": true})";
    MissionGame quiet;
    const auto r = Sweep(quiet, only);
    CHECK(r.status == maba::TaskStatus::kSkipped && r.message == "no campaign bonus now");
    CHECK(!quiet.mission_opened && r.reports_ap_used && r.ap_used == 0);
    MissionGame campaign;
    campaign.StartCampaign();
    CHECK(Sweep(campaign, only).status == maba::TaskStatus::kSucceeded);
    CHECK((campaign.sweeps == Sweeps{{1, 1}}));
}
