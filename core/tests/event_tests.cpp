// SPDX-License-Identifier: AGPL-3.0-only
// SPDX-FileCopyrightText: 2026 MabaAssistantBlueArchive contributors
// tasks/spend_event.json run against small fakes of the event page: the story stages with the movie
// the game may play after one of them, and quests that open one after the other.
#include <algorithm>
#include <cstdio>
#include <map>
#include <string>
#include <vector>

#include "fakes.h"
#include "maba/navigator.h"
#include "maba/popup.h"
#include "maba/task.h"
#include "maba/task_runner.h"
#include "test_framework.h"

namespace {

// main screen -> campaign -> event page (story tab) -> stage window -> story -> event page.
class EventGame : public maba_test::SceneController, public maba::IOcr {
public:
    enum : std::size_t { kMain = 0, kCampaign, kEvent, kStage, kEventDone, kMovie, kSkipQuestion, kSecondBanner };

    explicit EventGame(int stories) : SceneController({11, 12, 13, 14, 15, 16, 17, 18}), stories_(stories) {
        matcher.Add("main.png", {11});
        matcher.Add("campaign_title.png", {12, 18});
        matcher.Add("home.png", {12, 13, 15, 18}, {1200, 10, 40, 30});
        matcher.Add("event_title.png", {13, 15});
        matcher.Add("event_story_tag.png", {13}, {700, 300, 40, 20});
        matcher.Add("stage_episode_enter.png", {14}, {600, 500, 40, 20});
        matcher.Add("popup_lobby_skip_question.png", {17}, {600, 320, 40, 20});
        matcher.Add("dialog_ok_button.png", {17}, {760, 490, 40, 20});
        for (auto s : {kEvent, kEventDone}) Paint(s, 700, 95, 200, 30, {250, 250, 250});  // story tab chosen
        on_click = [this](maba::Point p, FakeController&) { Clicked(p); };
        before_screenshot = [this](FakeController&) {
            if (movie_in > 0 && --movie_in == 0) scene = kMovie;
        };
        back_to = {{kStage, kEvent}};
    }

    // Two events: a white box with a dot per banner under the banner, the dot of the one shown lit.
    // The older event is shown at first. With one event there is no box at all.
    void AddSecondEvent() {
        for (auto s : {kCampaign, kSecondBanner}) Paint(s, 91, 222, 24, 13, {245, 245, 245});
        Paint(kCampaign, 96, 226, 4, 4, {255, 190, 40});
        Paint(kSecondBanner, 106, 226, 4, 4, {255, 190, 40});
        two_events_ = true;
    }

    bool Swipe(maba::Point from, maba::Point to, int) override {
        if (scene == kCampaign || scene == kSecondBanner) {
            ++banner_swipes;
            if (two_events_) scene = to.x > from.x ? kCampaign : kSecondBanner;
        }
        return true;
    }

    bool Back() override {
        if (scene == kEvent || scene == kEventDone) ++backs_on_event;
        if (scene == kMovie) {  // back opens the question whether to skip the movie
            ++backs;
            scene = kSkipQuestion;
            return true;
        }
        return SceneController::Back();
    }

    std::vector<maba::OcrResult> Recognize(const maba::Frame&, const maba::Rect&, const std::string&) override {
        return {{std::to_string(ap) + "/240", {}, 0.9f}};
    }

    maba_test::SceneMatcher matcher;
    bool movie = false;  // the last story stage is followed by a movie
    int ap = 500, played = 0, backs_on_event = 0, banner_swipes = 0;
    bool opened_second = false;  // the older event was opened

private:
    struct Bgr { std::uint8_t b, g, r; };

    void Paint(std::size_t at_scene, int x0, int y0, int w, int h, Bgr c) {
        maba::Frame& f = scenes[at_scene];
        for (int y = y0; y < y0 + h; ++y)
            for (int x = x0; x < x0 + w; ++x) {
                const std::size_t i = (static_cast<std::size_t>(y) * f.width + x) * 3;
                f.bgr[i] = c.b, f.bgr[i + 1] = c.g, f.bgr[i + 2] = c.r;
            }
    }

    void Clicked(maba::Point p) {
        const auto at = [&](int x, int y) { return p.x == x && p.y == y; };
        if (scene == kMain && at(1150, 600)) scene = two_events_ ? kSecondBanner : kCampaign;
        else if (scene == kSecondBanner && at(95, 165)) opened_second = true, scene = kEvent;
        else if (scene == kCampaign && at(95, 165)) scene = kEvent;
        else if (scene == kEvent && at(720 + 307, 310 - 16)) scene = kStage;
        else if (scene == kStage && at(620, 510)) {
            ++played;
            ap -= 10;
            const bool last = --stories_ == 0;
            scene = last ? kEventDone : kEvent;
            // The movie starts once the event page has shown: a moment after the story ended.
            if (last && movie) movie_in = 2;
        } else if (scene == kSkipQuestion && at(780, 500)) {
            scene = kEventDone;
        }
        if (at(1220, 25) && (scene == kCampaign || scene == kEvent || scene == kEventDone)) scene = kMain;
    }

    int stories_, movie_in = 0;
    bool two_events_ = false;
};

template <typename Game>
maba::TaskRunResult Play(Game& game, const std::string& settings) {
    std::map<std::string, maba::PageDef> pages;
    const auto page = [&](const std::string& json) {
        const auto p = maba::ParsePage(json);
        CHECK(p.ok);
        pages[p.page.id] = p.page;
    };
    const std::string home = R"({"to": "main_menu", "click": {"template": "home.png"}})";
    page(R"({"id": "main_menu", "anchors": [{"template": "main.png"}], "transitions": [{"to": "campaign", "click": {"x": 1150, "y": 600}}]})");
    page(R"({"id": "campaign", "anchors": [{"template": "campaign_title.png"}], "transitions": [)" + home + "]}");
    page(R"({"id": "event", "anchors": [{"template": "event_title.png"}], "transitions": [)" + home + "]}");
    const auto popups = maba::LoadPopupDir(std::string(MABA_SOURCE_DIR) + "/popups");
    CHECK(popups.ok);
    maba_test::ManualClock clock;
    maba::PopupHandler handler(game.matcher, popups.popups, {});
    maba::NavigatorOptions nav_options;
    nav_options.after_back = std::chrono::milliseconds{100};
    maba::Navigator nav(game, game.matcher, pages, handler, clock, nav_options);

    const auto set = maba::LoadTaskDir(std::string(MABA_SOURCE_DIR) + "/tasks");
    CHECK(set.ok);
    maba::RunnerOptions options;
    std::string error;
    if (!maba::ResolveSettings(set.tasks, R"({"spend_event": )" + settings + "}", options.settings, error)) {
        std::printf("%s\n", error.c_str());
        CHECK(false);
        return {};
    }
    maba::TaskRunner runner(nav, &game, options);
    const auto task = std::find_if(set.tasks.begin(), set.tasks.end(), [](const maba::TaskSpec& t) { return t.id == "spend_event"; });
    const auto r = runner.RunTask(*task);
    if (!r.message.empty()) std::printf("  event: %s\n", r.message.c_str());
    return r;
}

const std::string kStory = R"({"event_story": true, "clear_quests": false})";

// The quest tab: quests open one after the other. After a battle the page shows the list as it was
// for a moment (the quest just cleared still with grey stars), then scrolls it and unlocks the next
// quest; only then does the list hold the next quest with grey stars (seen 2026-12-22). Counted in
// looks at the screen: the task reads the list about five looks after the battle.
class QuestGame : public maba_test::SceneController, public maba::IOcr {
public:
    enum : std::size_t { kMain = 0, kCampaign, kQuests, kInfo, kFormation, kArrived, kScrolling, kAllClear };

    explicit QuestGame(int quests) : SceneController({11, 12, 13, 14, 15, 16, 17, 18}), quests_(quests) {
        matcher.Add("main.png", {11});
        matcher.Add("campaign_title.png", {12});
        matcher.Add("home.png", {12, 13, 16, 17, 18}, {1200, 10, 40, 30});
        matcher.Add("event_title.png", {13, 16, 17, 18});
        matcher.Add("event_quest_tab_active.png", {13, 16, 17, 18});
        matcher.Add("stage_no_stars.png", {13, 16}, {700, 300, 40, 20});
        matcher.Add("popup_stage_info_title.png", {14});
        matcher.Add("stage_mission_start.png", {14}, {900, 520, 40, 20});
        matcher.Add("formation_title.png", {15});
        matcher.Add("formation_sortie.png", {15}, {1150, 640, 40, 20});
        on_click = [this](maba::Point p, FakeController&) { Clicked(p); };
        before_screenshot = [this](FakeController&) {
            if (shots_ < 0) return;
            ++shots_;
            if (shots_ == 4) scene = kScrolling;
            if (scene == kScrolling) {  // the list moves: every look at it differs
                const auto shade = static_cast<std::uint8_t>(30 + 15 * shots_);
                Paint(kScrolling, 680, 130, 560, 560, {shade, shade, shade});
            }
            if (shots_ == 13) {
                scene = cleared_ < quests_ ? kQuests : kAllClear;
                shots_ = -1;
            }
        };
        back_to = {{kInfo, kQuests}};
    }

    std::vector<maba::OcrResult> Recognize(const maba::Frame&, const maba::Rect&, const std::string&) override {
        return {{std::to_string(ap) + "/240", {}, 0.9f}};
    }

    maba_test::SceneMatcher matcher;
    int ap = 500;
    std::vector<int> fought;  // the quest of each battle

private:
    struct Bgr { std::uint8_t b, g, r; };

    void Paint(std::size_t at_scene, int x0, int y0, int w, int h, Bgr c) {
        maba::Frame& f = scenes[at_scene];
        for (int y = y0; y < y0 + h; ++y)
            for (int x = x0; x < x0 + w; ++x) {
                const std::size_t i = (static_cast<std::size_t>(y) * f.width + x) * 3;
                f.bgr[i] = c.b, f.bgr[i + 1] = c.g, f.bgr[i + 2] = c.r;
            }
    }

    void Clicked(maba::Point p) {
        const auto at = [&](int x, int y) { return p.x == x && p.y == y; };
        if (scene == kMain && at(1150, 600)) scene = kCampaign;
        else if (scene == kCampaign && at(95, 165)) scene = kQuests;
        else if ((scene == kQuests || scene == kArrived) && at(720 + 397, 310 - 16)) {
            // The top quest with grey stars: the one just cleared while the list is not updated yet.
            open_ = scene == kArrived ? cleared_ : cleared_ + 1;
            const auto shade = static_cast<std::uint8_t>(40 * open_);
            Paint(kInfo, 140, 195, 400, 40, {shade, shade, shade});  // the quest's number and name
            scene = kInfo;
        } else if (scene == kInfo && at(920, 530)) scene = kFormation;
        else if (scene == kFormation && at(1170, 650)) {
            fought.push_back(open_);
            ap -= 10;
            cleared_ = std::max(cleared_, open_);
            scene = kArrived;
            shots_ = 0;
        }
        if (at(1220, 25) && (scene == kCampaign || scene == kQuests || scene == kAllClear)) scene = kMain;
    }

    int quests_, cleared_ = 0, open_ = 0, shots_ = -1;
};

}  // namespace

MABA_TEST(EventPlaysTheOpenStoryStages) {
    EventGame game(3);
    const auto r = Play(game, kStory);
    CHECK(r.status == maba::TaskStatus::kSkipped && r.message == "nothing to sweep here");  // no quest tab here
    CHECK(game.played == 3 && game.scene == EventGame::kMain);
    CHECK(r.ap_used && *r.ap_used == 30);
    CHECK(game.backs == 0);  // nothing covered the event page: back is never pressed
}

// One event has no dots under its banner: there is nothing to swipe to (seen 2027-01-02).
MABA_TEST(EventOpensTheOnlyBannerWithoutSwiping) {
    EventGame game(1);
    Play(game, kStory);
    CHECK(game.played == 1 && game.banner_swipes == 0);
}

MABA_TEST(EventSwipesToTheChosenBannerOfTwo) {
    EventGame newest(1);
    newest.AddSecondEvent();
    Play(newest, kStory);
    CHECK(newest.played == 1 && newest.banner_swipes == 1 && !newest.opened_second);
    EventGame second(1);
    second.AddSecondEvent();
    Play(second, R"({"event_story": true, "clear_quests": false, "event_banner": 2})");
    CHECK(second.played == 1 && second.opened_second);
}

// After a story stage the game may play a movie over the event page (seen 2026-12-22). Back asks
// whether to skip it, and the popup for that question confirms.
MABA_TEST(EventSkipsAMovieAfterAStory) {
    EventGame game(2);
    game.movie = true;
    const auto r = Play(game, kStory);
    CHECK(r.status == maba::TaskStatus::kSkipped && r.message == "nothing to sweep here");
    CHECK(game.played == 2 && game.scene == EventGame::kMain);
    CHECK(r.ap_used && *r.ap_used == 20);
    CHECK(game.backs == 1 && game.backs_on_event == 0);  // one back, on the movie, never on the page
}

// Every quest that opens is played: the list is read again only once it has stopped moving.
MABA_TEST(EventClearsTheQuestsThatOpenOneAfterTheOther) {
    QuestGame game(3);
    const auto r = Play(game, R"({"event_story": false, "clear_quests": true, "quest_stage": "highest"})");
    CHECK(r.status == maba::TaskStatus::kSkipped && r.message == "nothing to sweep here");  // nothing has 3 stars here
    CHECK((game.fought == std::vector<int>{1, 2, 3}));
    CHECK(r.ap_used && *r.ap_used == 30);
    CHECK(game.scene == QuestGame::kMain);
}
