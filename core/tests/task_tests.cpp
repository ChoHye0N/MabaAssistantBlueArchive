// SPDX-License-Identifier: AGPL-3.0-only
// SPDX-FileCopyrightText: 2026 MabaAssistantBlueArchive contributors
// Task definitions and the task runner.
#include <algorithm>
#include <atomic>
#include <filesystem>
#include <fstream>
#include <map>
#include <string>
#include <vector>

#include "fakes.h"
#include "maba/task.h"
#include "maba/task_runner.h"
#include "nav_rig.h"
#include "test_framework.h"

namespace {

using maba_test::NavRig;

maba::TaskSpec Task(const char* json) {
    const auto t = maba::ParseTask(json);
    if (!t.ok) std::printf("task parse error: %s\n", t.error.c_str());
    CHECK(t.ok);
    return t.task;
}

MABA_TEST(TaskParsesSteps) {
    const auto t = maba::ParseTask(R"({
      "id": "mail_claim_all", "after": ["spend_ap"], "needs_ocr": false,
      "steps": [
        {"action": "goto", "page": "mail"},
        {"action": "click", "template": "mail_claim.png", "timeout_ms": 3000},
        {"action": "click_if_present", "template": "ok.png", "optional": true, "repeat": 3},
        {"action": "click", "x": 10, "y": 20},
        {"action": "sleep", "sleep_ms": 500},
        {"action": "read_number", "roi": {"x": 1, "y": 2, "w": 30, "h": 10}, "store": "ap"},
        {"action": "back"},
        {"action": "return_home"}
      ]})");
    CHECK(t.ok);
    CHECK(t.task.steps.size() == 8);
    CHECK(t.task.name == "mail_claim_all");
    CHECK(t.task.steps[1].timeout_ms == 3000);
    CHECK(t.task.steps[2].repeat == 3 && t.task.steps[2].optional);
    CHECK(t.task.steps[3].point.has_value());
    CHECK(t.task.steps[5].store == "ap");
}

MABA_TEST(TaskRejectsBadSteps) {
    CHECK(!maba::ParseTask(R"({"id": "a", "steps": [{"action": "fly"}]})").ok);
    CHECK(!maba::ParseTask(R"({"id": "a", "steps": [{"action": "goto"}]})").ok);
    CHECK(!maba::ParseTask(R"({"id": "a", "steps": [{"action": "sleep", "sleep_ms": 999999}]})").ok);
    CHECK(!maba::ParseTask(R"({"id": "a", "steps": [{"action": "click", "template": "x.png", "repeat": 0}]})").ok);
    CHECK(!maba::ParseTask(R"({"id": "a", "steps": [{"action": "read_number", "store": "ap"}]})").ok);
    CHECK(!maba::ParseTask(R"({"id": "a", "after": "b"})").ok);
}

MABA_TEST(ValidateTasksFindsUnknownPagesAndDeps) {
    NavRig rig;
    std::vector<maba::TaskSpec> tasks = {
        Task(R"({"id": "a", "after": ["zzz"], "steps": [{"action": "goto", "page": "nowhere"}]})")};
    CHECK(maba::ValidateTasks(tasks, rig.pages).size() == 2);
}

MABA_TEST(RunTaskClaimsMailAndReadsNumber) {
    NavRig rig;
    maba_test::FakeOcr ocr;
    ocr.results = {{"0/240", {20, 0, 30, 10}, 0.9f}, {"12", {0, 0, 20, 10}, 0.9f}};
    maba::TaskRunner runner(rig.Nav(), &ocr);
    const auto task = Task(R"({"id": "mail_claim_all", "steps": [
        {"action": "goto", "page": "mail"},
        {"action": "click", "template": "mail_claim.png"},
        {"action": "read_number", "roi": {"x": 1, "y": 2, "w": 30, "h": 10}, "store": "ap"}]})");
    const maba::TaskRunResult r = runner.RunTask(task);
    CHECK(r.status == maba::TaskStatus::kSucceeded);
    CHECK(rig.controller.clicks.size() == 2);
    CHECK(rig.controller.clicks.size() == 2 && rig.controller.clicks[1].x == 1050);
    CHECK(r.values.count("ap") && r.values.at("ap") == 120);
    CHECK(r.values.count("ap_max") && r.values.at("ap_max") == 240);
    CHECK(ocr.last_language == "ko");
}

MABA_TEST(RunTaskFailsWithStepInfo) {
    NavRig rig;
    maba::TaskRunner runner(rig.Nav(), nullptr);
    const auto task = Task(R"({"id": "t", "steps": [
        {"action": "goto", "page": "mail"},
        {"action": "click", "template": "shop_title.png", "timeout_ms": 1000}]})");
    const maba::TaskRunResult r = runner.RunTask(task);
    CHECK(r.status == maba::TaskStatus::kFailed);
    CHECK(r.message.find("step 2 (click)") != std::string::npos);
}

MABA_TEST(OptionalAndIfPresentStepsDoNotFail) {
    NavRig rig;
    maba::TaskRunner runner(rig.Nav(), nullptr);
    const auto task = Task(R"({"id": "t", "steps": [
        {"action": "click_if_present", "template": "shop_title.png", "timeout_ms": 500},
        {"action": "read_number", "roi": {"x": 1, "y": 2, "w": 30, "h": 10}, "store": "ap", "optional": true},
        {"action": "wait_page", "page": "main_menu"}]})");
    const maba::TaskRunResult r = runner.RunTask(task);
    CHECK(r.status == maba::TaskStatus::kSucceeded);
    CHECK(rig.controller.clicks.empty());
}

MABA_TEST(RunOrdersSkipsAndBlocksDependents) {
    NavRig rig;
    std::vector<maba::TaskRunResult> events;
    maba::RunnerOptions options;
    options.on_task = [&](const maba::TaskRunResult& r) { events.push_back(r); };
    maba::TaskRunner runner(rig.Nav(), nullptr, options);
    const std::vector<maba::TaskSpec> tasks = {
        Task(R"({"id": "mission", "after": ["mail"], "steps": [{"action": "goto", "page": "shop"}]})"),
        Task(R"({"id": "mail", "after": ["spend_ap"], "steps": [{"action": "goto", "page": "mail"}]})"),
        Task(R"({"id": "spend_ap", "steps": [{"action": "click", "template": "missing.png", "timeout_ms": 500}]})"),
        Task(R"({"id": "cafe"})"),
    };
    const maba::RunReport report = runner.Run(tasks, {"mission", "mail", "spend_ap", "cafe"});
    CHECK(report.error.empty());
    CHECK(!report.ok);
    CHECK(report.tasks.size() == 4);
    if (report.tasks.size() == 4) {
        CHECK(report.tasks[0].id == "spend_ap" && report.tasks[0].status == maba::TaskStatus::kFailed);
        CHECK(report.tasks[1].id == "mail" && report.tasks[1].status == maba::TaskStatus::kSkipped);
        CHECK(report.tasks[2].id == "mission" && report.tasks[2].status == maba::TaskStatus::kSkipped);
        CHECK(report.tasks[3].id == "cafe" && report.tasks[3].message == "not implemented yet");
    }
    CHECK(events.size() == 5);  // spend_ap running + 4 results
}

MABA_TEST(OrderSetsRunOrderWithoutBlocking) {
    NavRig rig;
    std::vector<maba::TaskSpec> tasks = {
        Task(R"({"id": "a_last", "order": 30, "steps": [{"action": "goto", "page": "mail"}]})"),
        Task(R"({"id": "b_first", "order": 10, "steps": [{"action": "click", "template": "missing.png", "timeout_ms": 500}]})"),
        Task(R"({"id": "c_second", "order": 20, "steps": [{"action": "goto", "page": "shop"}]})"),
        Task(R"({"id": "d_default"})"),
    };
    CHECK(tasks[3].order == maba::kDefaultTaskOrder);
    maba::SortTasksByOrder(tasks);
    CHECK(tasks[0].id == "b_first" && tasks[1].id == "c_second" && tasks[2].id == "a_last");
    maba::TaskRunner runner(rig.Nav(), nullptr);
    const maba::RunReport report = runner.Run(tasks, {"a_last", "b_first", "c_second"});
    CHECK(report.tasks.size() == 3);
    if (report.tasks.size() == 3) {
        CHECK(report.tasks[0].id == "b_first" && report.tasks[0].status == maba::TaskStatus::kFailed);
        // order alone does not block: later tasks still run after a failure
        CHECK(report.tasks[1].id == "c_second" && report.tasks[1].status == maba::TaskStatus::kSucceeded);
        CHECK(report.tasks[2].id == "a_last" && report.tasks[2].status == maba::TaskStatus::kSucceeded);
    }
    CHECK(!maba::ParseTask(R"({"id": "x", "order": -1})").ok);
}

MABA_TEST(SelectedOrderRunsInTheGivenOrderButKeepsAfter) {
    NavRig rig;
    std::vector<maba::TaskSpec> tasks = {
        Task(R"({"id": "spend", "order": 10, "steps": [{"action": "goto", "page": "shop"}]})"),
        Task(R"({"id": "mail", "order": 20, "after": ["spend"], "steps": [{"action": "goto", "page": "mail"}]})"),
        Task(R"({"id": "cafe", "order": 30, "steps": [{"action": "goto", "page": "main_menu"}]})"),
    };
    maba::SortTasksByOrder(tasks);
    maba::TaskRunner runner(rig.Nav(), nullptr);
    const maba::RunReport report = runner.Run(tasks, {"cafe", "mail", "spend"}, true);
    CHECK(report.ok && report.tasks.size() == 3);
    if (report.tasks.size() == 3) {
        CHECK(report.tasks[0].id == "cafe");   // moved to the front
        CHECK(report.tasks[1].id == "spend");  // mail waits for it
        CHECK(report.tasks[2].id == "mail");
    }
}

MABA_TEST(SelectedOrderDoesNotWaitForTasksThatAreNotSelected) {
    NavRig rig;
    std::vector<maba::TaskSpec> tasks = {
        Task(R"({"id": "spend", "order": 10, "steps": [{"action": "goto", "page": "shop"}]})"),
        Task(R"({"id": "mail", "order": 20, "after": ["spend"], "steps": [{"action": "goto", "page": "mail"}]})"),
        Task(R"({"id": "cafe", "order": 30, "steps": [{"action": "goto", "page": "main_menu"}]})"),
    };
    maba::SortTasksByOrder(tasks);
    maba::TaskRunner runner(rig.Nav(), nullptr);
    const maba::RunReport report = runner.Run(tasks, {"mail", "cafe"}, true);
    CHECK(report.ok && report.tasks.size() == 2);
    if (report.tasks.size() == 2) {
        CHECK(report.tasks[0].id == "mail");  // "spend" is not selected: nothing to wait for
        CHECK(report.tasks[1].id == "cafe");
    }
}

MABA_TEST(RunEntersGameBeforeFirstTask) {
    NavRig rig;
    rig.pages["main_menu"].enter = maba::EnterSpec{{640, 100}, {}, 5, std::chrono::milliseconds{100}};
    rig.controller.scene = NavRig::kUnknownScene;
    rig.controller.clicks_to.push_back({NavRig::kUnknownScene, {640, 100}, NavRig::kMainScene});
    maba::TaskRunner runner(rig.Nav(), nullptr);
    const std::vector<maba::TaskSpec> tasks = {
        Task(R"({"id": "mail", "steps": [{"action": "goto", "page": "mail"}]})"),
    };
    const maba::RunReport report = runner.Run(tasks, {"mail"});
    CHECK(report.ok);
    CHECK(rig.controller.backs == 0);  // tapped through, never pressed back
    CHECK(!rig.controller.clicks.empty() && rig.controller.clicks[0].x == 640 &&
          rig.controller.clicks[0].y == 100);
}

MABA_TEST(NotImplementedDependencyDoesNotBlock) {
    NavRig rig;
    maba::TaskRunner runner(rig.Nav(), nullptr);
    const std::vector<maba::TaskSpec> tasks = {
        Task(R"({"id": "spend_ap"})"),
        Task(R"({"id": "mail", "after": ["spend_ap"], "steps": [{"action": "goto", "page": "mail"}]})"),
    };
    const maba::RunReport report = runner.Run(tasks, {"mail", "spend_ap"});
    CHECK(report.ok);
    CHECK(report.tasks.size() == 2 && report.tasks[1].status == maba::TaskStatus::kSucceeded);
}

MABA_TEST(ATaskSkippingItselfDoesNotBlockTheNext) {
    NavRig rig;
    maba::TaskRunner runner(rig.Nav(), nullptr);
    const std::vector<maba::TaskSpec> tasks = {
        Task(R"({"id": "spend_ap", "steps": [{"action": "end", "status": "skipped", "message": "not enough AP"}]})"),
        Task(R"({"id": "mail", "after": ["spend_ap"], "steps": [{"action": "goto", "page": "mail"}]})"),
    };
    const maba::RunReport report = runner.Run(tasks, {"mail", "spend_ap"});
    CHECK(report.ok);
    CHECK(report.tasks.size() == 2 && report.tasks[1].status == maba::TaskStatus::kSucceeded);
}

MABA_TEST(RetryRunsARepeatableFailureAgainAndThenWhatItHeldBack) {
    NavRig rig;
    std::vector<std::string> finished;
    maba::RunnerOptions options;
    options.retry_failed = 1;
    options.on_task = [&](const maba::TaskRunResult& r) {
        if (r.status == maba::TaskStatus::kRunning) return;
        finished.push_back(r.id + ":" + maba::ToString(r.status));
        // The button shows up after the first failure, as after a hiccup of the game.
        if (r.id == "spend" && r.status == maba::TaskStatus::kFailed) rig.matcher.Add("late.png", {11});
    };
    maba::TaskRunner runner(rig.Nav(), nullptr, options);
    const std::vector<maba::TaskSpec> tasks = {
        Task(R"({"id": "spend", "order": 1, "retry": true,
                 "steps": [{"action": "wait_template", "template": "late.png", "timeout_ms": 500}]})"),
        Task(R"({"id": "mail", "order": 2, "after": ["spend"], "steps": [{"action": "goto", "page": "mail"}]})"),
        Task(R"({"id": "shop", "order": 3, "steps": [{"action": "goto", "page": "shop"}]})"),
    };
    const maba::RunReport report = runner.Run(tasks, {"spend", "mail", "shop"});
    CHECK(report.ok);
    CHECK(report.tasks.size() == 3);
    for (const auto& t : report.tasks) CHECK(t.status == maba::TaskStatus::kSucceeded);
    const std::vector<std::string> expected = {"spend:failed", "mail:skipped", "shop:succeeded", "spend:succeeded",
                                               "mail:succeeded"};
    CHECK(finished == expected);
}

MABA_TEST(RetryLeavesTasksThatMayNotBeRepeated) {
    NavRig rig;
    int spend_runs = 0, claim_runs = 0;
    maba::RunnerOptions options;
    options.retry_failed = 2;
    options.on_task = [&](const maba::TaskRunResult& r) {
        if (r.status != maba::TaskStatus::kRunning) return;
        if (r.id == "spend") ++spend_runs;
        if (r.id == "claim") ++claim_runs;
    };
    maba::TaskRunner runner(rig.Nav(), nullptr, options);
    const std::vector<maba::TaskSpec> tasks = {
        Task(R"({"id": "spend", "order": 1,
                 "steps": [{"action": "wait_template", "template": "missing.png", "timeout_ms": 500}]})"),
        Task(R"({"id": "mail", "order": 2, "after": ["spend"], "steps": [{"action": "goto", "page": "mail"}]})"),
        Task(R"({"id": "claim", "order": 3, "retry": true,
                 "steps": [{"action": "wait_template", "template": "missing.png", "timeout_ms": 500}]})"),
    };
    const maba::RunReport report = runner.Run(tasks, {"spend", "mail", "claim"});
    CHECK(!report.ok);
    CHECK(spend_runs == 1);   // not marked: a second run could spend twice
    CHECK(claim_runs == 3);   // the first run and both rounds
    CHECK(report.tasks.size() == 3);
    if (report.tasks.size() == 3) {
        CHECK(report.tasks[0].status == maba::TaskStatus::kFailed);
        CHECK(report.tasks[1].status == maba::TaskStatus::kSkipped);  // still held back
        CHECK(report.tasks[2].status == maba::TaskStatus::kFailed);
    }
}

MABA_TEST(AGameThatClosedIsBroughtBackBeforeTheTask) {
    const std::vector<maba::TaskSpec> tasks = {Task(R"({"id": "mail", "steps": [{"action": "goto", "page": "mail"}]})")};
    {
        NavRig rig;
        rig.controller.scene = NavRig::kUnknownScene;  // no way home from here
        maba::TaskRunner runner(rig.Nav(), nullptr);
        CHECK(!runner.Run(tasks, {"mail"}).ok);
    }
    NavRig rig;
    rig.controller.scene = NavRig::kUnknownScene;
    int calls = 0;
    maba::RunnerOptions options;
    options.recover = [&] {
        ++calls;
        rig.controller.scene = NavRig::kMainScene;  // the game is back on its main screen
        return true;
    };
    maba::TaskRunner runner(rig.Nav(), nullptr, options);
    const maba::RunReport report = runner.Run(tasks, {"mail"});
    CHECK(report.ok);
    CHECK(calls == 1);
}

MABA_TEST(RecoveryIsCappedAndCanDecline) {
    const std::vector<maba::TaskSpec> tasks = {
        Task(R"({"id": "a", "order": 1, "steps": [{"action": "goto", "page": "mail"}]})"),
        Task(R"({"id": "b", "order": 2, "steps": [{"action": "goto", "page": "mail"}]})"),
        Task(R"({"id": "c", "order": 3, "steps": [{"action": "goto", "page": "mail"}]})"),
    };
    NavRig rig;
    rig.controller.scene = NavRig::kUnknownScene;
    int calls = 0;
    maba::RunnerOptions options;
    options.max_recoveries = 2;
    options.recover = [&] {
        ++calls;
        return true;  // says the game is back, but the screen stays unknown
    };
    maba::TaskRunner runner(rig.Nav(), nullptr, options);
    const maba::RunReport report = runner.Run(tasks, {"a", "b", "c"});
    CHECK(!report.ok);
    CHECK(calls == 2);

    NavRig rig2;
    rig2.controller.scene = NavRig::kUnknownScene;
    int declined = 0;
    maba::RunnerOptions options2;
    options2.recover = [&] {
        ++declined;
        return false;  // the game window is still there
    };
    maba::TaskRunner runner2(rig2.Nav(), nullptr, options2);
    CHECK(!runner2.Run(tasks, {"a", "b", "c"}).ok);
    CHECK(declined == 3);  // asked before each task, nothing done
}

MABA_TEST(RetrySkipsATaskThatHadAlreadySpent) {
    NavRig rig;
    int early = 0, late = 0;
    maba::RunnerOptions options;
    options.retry_failed = 1;
    options.on_task = [&](const maba::TaskRunResult& r) {
        if (r.status != maba::TaskStatus::kRunning) return;
        if (r.id == "early") ++early;
        if (r.id == "late") ++late;
    };
    maba::TaskRunner runner(rig.Nav(), nullptr, options);
    // "early" fails before its spending step, "late" fails after it.
    const std::vector<maba::TaskSpec> tasks = {
        Task(R"({"id": "early", "order": 1, "retry": true, "steps": [
                 {"action": "wait_template", "template": "missing.png", "timeout_ms": 500},
                 {"action": "click_if_present", "template": "main.png", "commits": true, "no_verify": true}]})"),
        Task(R"({"id": "late", "order": 2, "retry": true, "steps": [
                 {"action": "click_if_present", "template": "main.png", "commits": true, "no_verify": true},
                 {"action": "wait_template", "template": "missing.png", "timeout_ms": 500}]})"),
    };
    const maba::RunReport report = runner.Run(tasks, {"early", "late"});
    CHECK(!report.ok);
    CHECK(early == 2);
    CHECK(late == 1);
    CHECK(report.tasks.size() == 2 && !report.tasks[0].committed && report.tasks[1].committed);
}

MABA_TEST(RunRejectsUnknownTaskAndCycles) {
    NavRig rig;
    maba::TaskRunner runner(rig.Nav(), nullptr);
    CHECK(!runner.Run({Task(R"({"id": "a"})")}, {"b"}).error.empty());
    const std::vector<maba::TaskSpec> cyclic = {Task(R"({"id": "a", "after": ["b"]})"),
                                                Task(R"({"id": "b", "after": ["a"]})")};
    CHECK(!runner.Run(cyclic, {"a"}).error.empty());
}

MABA_TEST(RunCancelledMarksRemainingTasks) {
    NavRig rig;
    std::atomic<bool> cancel{true};
    rig.nav_options.cancel = &cancel;
    maba::RunnerOptions options;
    options.cancel = &cancel;
    maba::TaskRunner runner(rig.Nav(), nullptr, options);
    const std::vector<maba::TaskSpec> tasks = {
        Task(R"({"id": "a", "steps": [{"action": "goto", "page": "mail"}]})"),
        Task(R"({"id": "b", "steps": [{"action": "goto", "page": "shop"}]})")};
    const maba::RunReport report = runner.Run(tasks, {"a", "b"});
    CHECK(report.cancelled);
    CHECK(!report.ok);
    CHECK(report.tasks.size() == 2 && report.tasks[1].status == maba::TaskStatus::kCancelled);
    CHECK(rig.controller.clicks.empty());
}

MABA_TEST(ScheduleRoomsStepIsParsed) {
    const std::string head = R"({"id": "s", "steps": [{"action": "schedule_rooms", "locations_setting": "l", "prefer_setting": "p",
        "name_key": "k.", "tickets": "t", "name_roi": {"x": 1, "y": 1, "w": 10, "h": 10}, "next": {"x": 5, "y": 5},
        "open": {"template": "o.png"}, "list": {"template": "l.png"}, "info": {"template": "i.png"}, "start": {"template": "s.png"},
        "ticket_roi": {"x": 1, "y": 1, "w": 10, "h": 10}, "rooms": [{"x": 1, "y": 1}, {"x": 2, "y": 2}],
        "card": {"hsv_min": [0, 0, 0], "hsv_max": [1, 1, 1]}, "owned": {"hsv_min": [0, 0, 0], "hsv_max": [1, 1, 1]},
        "done": {"hsv_min": [0, 0, 0], "hsv_max": [1, 1, 1]},
        "card_rois": [{"x": 1, "y": 1, "w": 5, "h": 5}, {"x": 1, "y": 1, "w": 5, "h": 5}],
        "owned_rois": [{"x": 1, "y": 1, "w": 5, "h": 5}, {"x": 1, "y": 1, "w": 5, "h": 5}],)";
    const auto ok = maba::ParseTask(head + R"("done_rois": [{"x": 1, "y": 1, "w": 5, "h": 5}, {"x": 1, "y": 1, "w": 5, "h": 5}]}]})");
    CHECK(ok.ok);
    CHECK(ok.ok && ok.task.steps[0].schedule && ok.task.steps[0].schedule->rooms.size() == 2);
    CHECK(ok.ok && !ok.task.steps[0].schedule->clear && !ok.task.steps[0].schedule->tap_clear);
    const auto with_clear = maba::ParseTask(head + R"("clear": {"hsv_min": [0, 0, 235], "hsv_max": [180, 25, 255]},
        "tap_clear": {"x": 300, "y": 2},
        "done_rois": [{"x": 1, "y": 1, "w": 5, "h": 5}, {"x": 1, "y": 1, "w": 5, "h": 5}]}]})");
    CHECK(with_clear.ok && with_clear.task.steps[0].schedule->clear && with_clear.task.steps[0].schedule->tap_clear &&
          with_clear.task.steps[0].schedule->tap_clear->x == 300);
    // one area per room
    CHECK(!maba::ParseTask(head + R"("done_rois": [{"x": 1, "y": 1, "w": 5, "h": 5}]}]})").ok);
    CHECK(!maba::ParseTask(R"({"id": "s", "steps": [{"action": "schedule_rooms"}]})").ok);
}

MABA_TEST(ApUsedIsANumberZeroOrUnknown) {
    NavRig rig;
    maba_test::FakeOcr ocr;
    const char* spend = R"({"id": "spend", "spends_ap": true, "steps": [
        {"action": "read_number", "roi": {"x": 0, "y": 0, "w": 9, "h": 9}, "store": "ap_start", "optional": true},
        {"action": "click", "x": 3, "y": 3, "no_verify": true, "commits": true},
        {"action": "read_number", "roi": {"x": 0, "y": 0, "w": 9, "h": 9}, "store": "ap_end", "optional": true, "timeout_ms": 500},
        {"action": "subtract", "from": "ap_start", "value": "ap_end", "store": "ap_used"}]})";
    maba::TaskRunner runner(rig.Nav(), &ocr);
    ocr.queue = {{{"120", {}, 0.9f}}, {{"80", {}, 0.9f}}};
    auto r = runner.RunTask(Task(spend));
    CHECK(r.reports_ap_used && r.ap_used == 40);
    ocr.queue = {{{"120", {}, 0.9f}}};
    ocr.results = {};                     // the closing reading finds nothing
    r = runner.RunTask(Task(spend));
    CHECK(r.status == maba::TaskStatus::kSucceeded && r.reports_ap_used && !r.ap_used.has_value());
    r = runner.RunTask(Task(R"({"id": "spend", "spends_ap": true, "steps": [
        {"action": "end", "status": "skipped", "message": "not enough AP"},
        {"action": "subtract", "from": "ap_start", "value": "ap_end", "store": "ap_used"}]})"));
    CHECK(r.reports_ap_used && r.ap_used == 0);     // ended before spending
    CHECK(!runner.RunTask(Task(R"({"id": "t", "steps": [{"action": "back"}]})")).reports_ap_used);
    CHECK(!maba::ParseTask(R"({"id": "t", "spends_ap": true, "steps": [{"action": "back"}]})").ok);  // nothing stores ap_used
    CHECK(maba::ParseTask(R"({"id": "t", "spends_ap": true, "steps": []})").ok);  // not written yet
}

// The log says what a task that spends AP used, and "unknown" is a word, not a zero.
MABA_TEST(ApUsedIsLoggedAsANumberOrUnknown) {
    NavRig rig;
    maba_test::FakeOcr ocr;
    std::vector<std::string> lines;
    maba::TaskRunner runner(rig.Nav(), &ocr, {}, [&](maba::LogLevel, const std::string& m) { lines.push_back(m); });
    const auto has = [&](const char* line) { return std::find(lines.begin(), lines.end(), line) != lines.end(); };
    const char* spend = R"({"id": "spend", "spends_ap": true, "steps": [
        {"action": "read_number", "roi": {"x": 0, "y": 0, "w": 9, "h": 9}, "store": "ap_start", "optional": true},
        {"action": "click", "x": 3, "y": 3, "no_verify": true, "commits": true},
        {"action": "read_number", "roi": {"x": 0, "y": 0, "w": 9, "h": 9}, "store": "ap_end", "optional": true, "timeout_ms": 500},
        {"action": "subtract", "from": "ap_start", "value": "ap_end", "store": "ap_used"}]})";
    ocr.queue = {{{"120", {}, 0.9f}}, {{"80", {}, 0.9f}}};
    runner.RunTask(Task(spend));
    CHECK(has("spend: AP used 40"));
    lines.clear();
    ocr.queue = {{{"120", {}, 0.9f}}};
    ocr.results = {};
    runner.RunTask(Task(spend));
    CHECK(has("spend: AP used unknown (a reading failed)"));
    lines.clear();
    runner.RunTask(Task(R"({"id": "t", "steps": [{"action": "back"}]})"));
    for (const auto& line : lines) CHECK(line.find("AP used") == std::string::npos);
}

// A task that never started has spent nothing, and says so.
MABA_TEST(ATaskHeldBackReportsZeroApUsed) {
    NavRig rig;
    const std::vector<maba::TaskSpec> tasks = {
        Task(R"({"id": "first", "steps": [{"action": "fail", "message": "broken"}]})"),
        Task(R"({"id": "spend", "after": ["first"], "spends_ap": true, "steps": [
            {"action": "subtract", "from": "ap_start", "value": "ap_end", "store": "ap_used"}]})")};
    std::vector<maba::TaskRunResult> seen;
    maba::RunnerOptions options;
    options.on_task = [&](const maba::TaskRunResult& r) { seen.push_back(r); };
    maba::TaskRunner runner(rig.Nav(), nullptr, options);
    const auto report = runner.Run(tasks, {"first", "spend"});
    CHECK(!report.ok && report.tasks.size() == 2);
    if (report.tasks.size() != 2) return;
    const auto& held = report.tasks[1];
    CHECK(held.id == "spend" && held.status == maba::TaskStatus::kSkipped);
    CHECK(held.reports_ap_used && held.ap_used == 0);
    CHECK(!report.tasks[0].reports_ap_used);
    // The event the GUI gets carries it too.
    CHECK(!seen.empty() && seen.back().id == "spend" && seen.back().reports_ap_used && seen.back().ap_used == 0);
}

// The mission task as the GUI draws it: two blocks in the order they run, a switch each. With both
// switched off the task ends before it opens anything.
MABA_TEST(MissionSettingsAndTheSwitchedOffCase) {
    const auto set = maba::LoadTaskDir(std::string(MABA_SOURCE_DIR) + "/tasks");
    CHECK(set.ok);
    const auto it = std::find_if(set.tasks.begin(), set.tasks.end(), [](const auto& t) { return t.id == "spend_mission"; });
    CHECK(it != set.tasks.end());
    if (it == set.tasks.end()) return;
    const auto& task = *it;
    std::vector<std::string> keys;
    for (const auto& s : task.settings) keys.push_back(s.key);
    CHECK((keys == std::vector<std::string>{"batch", "batch_presets", "batch_rotate", "batch_runs", "batch_only_campaign",
                                            "sweep", "stage", "sweep_runs", "sweep_only_campaign"}));
    CHECK(task.group_sequence);
    for (const auto& s : task.settings) {
        const bool batch = s.key.rfind("batch", 0) == 0;
        CHECK(s.group == (batch ? "batch" : "sweep"));
        const std::string ui = s.key == "batch" || s.key == "sweep" ? "group_switch"
                               : s.key == "stage" || s.key == "batch_runs" || s.key == "sweep_runs" ? "" : "segmented";
        if (s.ui != ui) std::printf("%s: ui '%s'\n", s.key.c_str(), s.ui.c_str());
        CHECK(s.ui == ui);
        CHECK(s.zero_is == (s.key == "batch_runs" || s.key == "sweep_runs" ? "max" : ""));
        CHECK(s.min_items == (s.key == "batch_presets" ? 1 : 0));
        CHECK(!s.description.empty());
    }

    NavRig rig;
    maba::RunnerOptions options;
    std::string error;
    CHECK(maba::ResolveSettings({task}, R"({"spend_mission": {"batch": false, "sweep": false}})", options.settings, error));
    maba::TaskRunner runner(rig.Nav(), nullptr, options);
    const auto r = runner.RunTask(task);
    CHECK(r.status == maba::TaskStatus::kSkipped);
    CHECK(r.message == "nothing switched on");
    CHECK(rig.controller.clicks.empty());
}

// The ways the mission task ends without a sweep, on the task file itself. The mission page is the
// rig's mail scene. A grey frame has no campaign tag; `tag` paints one where the task looks for it.
MABA_TEST(MissionSaysWhyNothingWasSwept) {
    const auto set = maba::LoadTaskDir(std::string(MABA_SOURCE_DIR) + "/tasks");
    CHECK(set.ok);
    const auto it = std::find_if(set.tasks.begin(), set.tasks.end(), [](const auto& t) { return t.id == "spend_mission"; });
    CHECK(it != set.tasks.end());
    if (it == set.tasks.end()) return;
    struct Case {
        const char* settings;
        bool tag;
        const char* message;
    };
    const Case cases[] = {
        // Only the batch part is on, and no preset is chosen.
        {R"({"sweep": false})", false, "nothing to sweep here"},
        {R"({"sweep": false, "batch_only_campaign": true})", false, "no campaign bonus now"},
        {R"({"sweep": false, "batch_only_campaign": true})", true, "nothing to sweep here"},
        // The stage part is on; where it runs it finds no stage in the rig.
        {R"({"sweep_only_campaign": true})", false, "no campaign bonus now"},
        {R"({"batch": false, "sweep_only_campaign": true})", false, "no campaign bonus now"},
        {R"({"sweep_only_campaign": true})", true, "nothing to sweep here"},
        {R"({"batch_only_campaign": true})", false, "nothing to sweep here"},
        {"{}", false, "nothing to sweep here"},
    };
    for (const auto& c : cases) {
        NavRig rig;
        rig.pages.erase("mail");
        rig.AddPage(R"({"id": "mission_area", "anchors": [{"template": "mail_title.png"}],
                        "transitions": [{"to": "main_menu", "click": {"x": 40, "y": 40}}]})");
        rig.AddPage(R"({"id": "main_menu", "anchors": [{"template": "main.png"}],
                        "transitions": [{"to": "mission_area", "click": {"template": "mail_button.png"}}]})");
        if (c.tag) {
            maba::Frame& page = rig.controller.scenes[NavRig::kMailScene];
            for (int y = 245; y < 265; ++y) {
                for (int x = 130; x < 170; ++x) {
                    const std::size_t at = (static_cast<std::size_t>(y) * page.width + x) * 3;
                    page.bgr[at] = 170, page.bgr[at + 1] = 80, page.bgr[at + 2] = 255;  // the tag's pink
                }
            }
        }
        maba::RunnerOptions options;
        std::string error;
        CHECK(maba::ResolveSettings({*it}, std::string(R"({"spend_mission": )") + c.settings + "}", options.settings, error));
        maba::TaskRunner runner(rig.Nav(), nullptr, options);
        const auto r = runner.RunTask(*it);
        if (r.message != c.message) std::printf("%s tag=%d: %s\n", c.settings, c.tag, r.message.c_str());
        CHECK(r.status == maba::TaskStatus::kSkipped);
        CHECK(r.message == c.message);
        CHECK(rig.controller.scene == NavRig::kMainScene);  // back on the main screen
        CHECK(!r.committed);
        CHECK(r.reports_ap_used && r.ap_used == 0);  // nothing was spent
    }
}

// In a task that spends AP every way home after its first spending step comes right after the
// closing reading (`subtract` into `ap_used`). The order in the file stands in for "can follow".
bool WaysHomeReportAp(const std::vector<maba::Step>& steps, bool& spent) {
    bool ok = true;
    for (std::size_t i = 0; i < steps.size(); ++i) {
        const maba::Step& s = steps[i];
        if (s.commits) spent = true;
        if (s.action == maba::StepAction::kReturnHome && spent) {
            const bool read = i > 0 && steps[i - 1].action == maba::StepAction::kSubtract && steps[i - 1].store == "ap_used";
            if (!read) ok = false;
        }
        if (!WaysHomeReportAp(s.steps, spent)) ok = false;
        if (!WaysHomeReportAp(s.else_steps, spent)) ok = false;
        for (const auto& [value, body] : s.cases)
            if (!WaysHomeReportAp(body, spent)) ok = false;
    }
    return ok;
}

// What has few values is clicked in the GUI, and "as many as possible" is a choice there, not a 0 to type.
MABA_TEST(SettingsWithFewValuesAreDrawnAsButtons) {
    const auto set = maba::LoadTaskDir(std::string(MABA_SOURCE_DIR) + "/tasks");
    CHECK(set.ok);
    const auto drawn = [&](const std::string& task, const std::string& key) -> std::string {
        for (const auto& t : set.tasks)
            for (const auto& s : t.settings)
                if (t.id == task && s.key == key) return s.ui + "/" + s.zero_is;
        return "missing";
    };
    for (const auto& [task, key] : std::vector<std::pair<std::string, std::string>>{
             {"bounty", "location"}, {"craft", "quick_crafts"}, {"craft", "quick_preset"}, {"tactical_challenge", "matches"},
             {"tactical_challenge", "opponent"}, {"spend_event", "event_banner"}, {"spend_event", "quest_team"}})
        if (drawn(task, key) != "segmented/") {
            std::printf("%s.%s: %s\n", task.c_str(), key.c_str(), drawn(task, key).c_str());
            CHECK(false);
        }
    for (const std::string task : {"bounty", "scrimmage", "spend_event", "spend_mission"})
        if (drawn(task, "sweep_runs") != "/max") {
            std::printf("%s.sweep_runs: %s\n", task.c_str(), drawn(task, "sweep_runs").c_str());
            CHECK(false);
        }
}

MABA_TEST(RepoTaskFilesLoad) {
    const auto set = maba::LoadTaskDir(std::string(MABA_SOURCE_DIR) + "/tasks");
    if (!set.ok) std::printf("%s\n", set.error.c_str());
    CHECK(set.ok);
    CHECK(set.tasks.size() >= 6);
    std::vector<maba::TaskDef> defs;
    for (const auto& t : set.tasks) defs.push_back(t.Order());
    const maba::OrderResult order = maba::ResolveOrder(defs);
    CHECK(order.ok);
    // The owner's run order (docs/ROADMAP.md); a task file that breaks it fails here.
    const std::vector<std::string> expected = {
        "account_before",  // reads the resources before anything changes them
        "cafe", "schedule", "circle", "free_package", "shop", "bounty", "commission",
        "scrimmage", "spend_event", "spend_mission",
        "attendance",  // after AP spending: at 999 AP the game refuses the book's rewards
        "tactical_challenge", "mail_claim_all", "mission_claim_all", "battle_pass",
        "account_info"};  // last: the record, and what the run changed
    std::vector<std::string> known;
    for (const auto& id : order.order)
        if (std::find(expected.begin(), expected.end(), id) != expected.end()) known.push_back(id);
    CHECK(known == expected);
    // The two readings are fixed to the ends of a run; nothing else is.
    for (const auto& task : set.tasks) {
        const maba::Pin pin = task.id == "account_before" ? maba::Pin::kFirst
                              : task.id == "account_info" ? maba::Pin::kLast : maba::Pin::kNone;
        if (task.pin != pin) std::printf("%s: pin '%s'\n", task.id.c_str(), maba::ToString(task.pin));
        CHECK(task.pin == pin);
    }
    // The tasks that spend AP say how much they used.
    std::vector<std::string> spenders;
    for (const auto& task : set.tasks)
        if (task.spends_ap) spenders.push_back(task.id);
    std::sort(spenders.begin(), spenders.end());
    CHECK((spenders == std::vector<std::string>{"commission", "scrimmage", "spend_event", "spend_mission"}));
    for (const auto& task : set.tasks) {
        if (!task.spends_ap) continue;
        bool spent = false;
        const bool reported = WaysHomeReportAp(task.steps, spent);
        if (!reported || !spent) std::printf("%s: a way home after spending without the AP reading\n", task.id.c_str());
        CHECK(spent);  // it has a step marked `commits`
        CHECK(reported);
    }
    const auto pages = maba::LoadPageDir(std::string(MABA_SOURCE_DIR) + "/pages");
    CHECK(pages.ok);
    const auto problems = maba::ValidateTasks(set.tasks, pages.pages);
    for (const auto& p : problems) std::printf("%s\n", p.c_str());
    CHECK(problems.empty());
    const auto popups = maba::LoadPopupDir(std::string(MABA_SOURCE_DIR) + "/popups");
    if (!popups.ok) std::printf("%s\n", popups.error.c_str());
    CHECK(popups.ok);
    // The data's own order keeps every soft hint (the warning is only for an order a player set).
    std::map<std::string, std::size_t> at;
    for (std::size_t i = 0; i < order.order.size(); ++i) at[order.order[i]] = i;
    for (const auto& t : set.tasks)
        for (const auto& later : t.prefer_before) {
            if (at[t.id] > at[later]) std::printf("%s comes after %s\n", t.id.c_str(), later.c_str());
            CHECK(at[t.id] < at[later]);
        }
}

MABA_TEST(SummaryLogsWhatTheTaskCounted) {
    NavRig rig;
    std::vector<std::string> lines;
    maba::TaskRunner runner(rig.Nav(), nullptr, {},
                            [&](maba::LogLevel, const std::string& m) { lines.push_back(m); });
    const auto r = runner.RunTask(Task(R"({"id": "t", "summary": "clicked {clicks} time(s), swept {sweeps}",
        "steps": [
          {"action": "click", "x": 3, "y": 3, "no_verify": true, "repeat": 2, "count": "clicks"},
          {"action": "click", "x": 3, "y": 3, "no_verify": true, "count": "sweeps",
           "when": {"present": {"template": "never.png"}}}]})"));
    CHECK(r.status == maba::TaskStatus::kSucceeded);
    CHECK(r.values.count("clicks") && r.values.at("clicks") == 2);
    CHECK(std::find(lines.begin(), lines.end(), "t: clicked 2 time(s), swept 0") != lines.end());
    // A name that no step counts or reads would always print 0: refused.
    CHECK(!maba::ParseTask(R"({"id": "t", "summary": "{nothing}", "steps": [{"action": "back"}]})").ok);
    CHECK(maba::ParseTask(R"({"id": "t", "summary": "AP {ap} of {ap_max}", "steps": [
        {"action": "read_number", "roi": {"x": 0, "y": 0, "w": 9, "h": 9}, "store": "ap"}]})").ok);
}

MABA_TEST(SelectedOrderWarnsWhenATaskThatGivesApComesLater) {
    NavRig rig;
    std::vector<maba::TaskSpec> tasks = {
        Task(R"({"id": "cafe", "order": 10, "prefer_before": ["spend"], "steps": [{"action": "goto", "page": "main_menu"}]})"),
        Task(R"({"id": "spend", "order": 20, "steps": [{"action": "goto", "page": "shop"}]})"),
    };
    std::vector<std::string> warnings;
    maba::TaskRunner runner(rig.Nav(), nullptr, {}, [&](maba::LogLevel level, const std::string& m) {
        if (level == maba::LogLevel::kWarn && m.rfind("order:", 0) == 0) warnings.push_back(m);
    });
    const maba::RunReport moved = runner.Run(tasks, {"spend", "cafe"}, true);
    CHECK(moved.ok && moved.tasks.size() == 2 && moved.tasks[0].id == "spend");  // the order stands
    CHECK(warnings.size() == 1 && warnings[0].find("'cafe' runs after 'spend'") != std::string::npos);
    warnings.clear();
    CHECK(runner.Run(tasks, {"cafe", "spend"}, true).ok);
    CHECK(runner.Run(tasks, {"spend"}, true).ok);  // nothing to compare with
    CHECK(warnings.empty());
}

MABA_TEST(LoadTaskDirRefusesAnUnknownPreferBefore) {
    const auto dir = std::filesystem::temp_directory_path() / "maba_prefer_before_test";
    std::filesystem::remove_all(dir);
    std::filesystem::create_directories(dir);
    std::ofstream(dir / "a.json") << R"({"id": "a", "prefer_before": ["b"], "steps": []})";
    CHECK(!maba::LoadTaskDir(dir).ok);
    std::ofstream(dir / "b.json") << R"({"id": "b", "steps": []})";
    CHECK(maba::LoadTaskDir(dir).ok);
    std::filesystem::remove_all(dir);
}

}  // namespace

MABA_TEST(PinnedTasksRunFirstAndLastWhateverTheOrder) {
    NavRig rig;
    std::vector<maba::TaskSpec> tasks = {
        Task(R"({"id": "record", "order": 1, "pin": "last", "steps": [{"action": "goto", "page": "mail"}]})"),
        Task(R"({"id": "cafe", "order": 10, "steps": [{"action": "goto", "page": "shop"}]})"),
        Task(R"({"id": "shop", "order": 20, "steps": [{"action": "goto", "page": "shop"}]})"),
        Task(R"({"id": "read", "order": 99, "pin": "first", "steps": [{"action": "goto", "page": "mail"}]})")};
    maba::SortTasksByOrder(tasks);
    maba::TaskRunner runner(rig.Nav(), nullptr);
    const auto ids = [](const maba::RunReport& r) {
        std::vector<std::string> out;
        for (const auto& t : r.tasks) out.push_back(t.id);
        return out;
    };
    const std::vector<std::string> players = {"read", "shop", "cafe", "record"}, datas = {"read", "cafe", "shop", "record"};
    CHECK(ids(runner.Run(tasks, {"record", "shop", "read", "cafe"}, true)) == players);
    CHECK(ids(runner.Run(tasks, {"record", "shop", "read", "cafe"})) == datas);
}

MABA_TEST(LastPinnedTaskRunsAfterSecondChances) {
    NavRig rig;
    std::vector<std::string> finished;
    maba::RunnerOptions options;
    options.retry_failed = 1;
    options.on_task = [&](const maba::TaskRunResult& r) {
        if (r.status == maba::TaskStatus::kRunning) return;
        finished.push_back(r.id + ":" + maba::ToString(r.status));
        if (r.id == "spend" && r.status == maba::TaskStatus::kFailed) rig.matcher.Add("late.png", {11});
    };
    maba::TaskRunner runner(rig.Nav(), nullptr, options);
    std::vector<maba::TaskSpec> tasks = {
        Task(R"({"id": "record", "order": 1, "pin": "last", "steps": [{"action": "goto", "page": "mail"}]})"),
        Task(R"({"id": "spend", "order": 10, "retry": true,
                 "steps": [{"action": "wait_template", "template": "late.png", "timeout_ms": 500}]})")};
    maba::SortTasksByOrder(tasks);
    const maba::RunReport report = runner.Run(tasks, {"spend", "record"});
    CHECK(report.ok);
    // The closing record includes what the repeated task did.
    const std::vector<std::string> expected = {"spend:failed", "spend:succeeded", "record:succeeded"};
    CHECK(finished == expected);
    CHECK(report.tasks.size() == 2 && report.tasks[0].id == "spend" && report.tasks[1].id == "record");
}

MABA_TEST(APinnedTaskTakesItsSecondTryAtOnce) {
    const std::vector<maba::TaskSpec> tasks = {
        Task(R"({"id": "read", "order": 1, "pin": "first", "retry": true,
                 "steps": [{"action": "wait_template", "template": "late.png", "timeout_ms": 500}]})"),
        Task(R"({"id": "shop", "order": 2, "steps": [{"action": "goto", "page": "shop"}]})")};
    for (const int retries : {1, 0}) {
        NavRig rig;
        std::vector<std::string> finished;
        maba::RunnerOptions options;
        options.retry_failed = retries;
        options.on_task = [&](const maba::TaskRunResult& r) {
            if (r.status == maba::TaskStatus::kRunning) return;
            finished.push_back(r.id + ":" + maba::ToString(r.status));
            if (r.id == "read" && r.status == maba::TaskStatus::kFailed) rig.matcher.Add("late.png", {11});
        };
        maba::TaskRunner runner(rig.Nav(), nullptr, options);
        const maba::RunReport report = runner.Run(tasks, {"read", "shop"});
        // A first reading repeated after the other tasks would not be a reading before the run.
        const std::vector<std::string> again = {"read:failed", "read:succeeded", "shop:succeeded"};
        const std::vector<std::string> once = {"read:failed", "shop:succeeded"};
        CHECK(finished == (retries == 1 ? again : once));
        CHECK(report.ok == (retries == 1));
        CHECK(report.tasks.size() == 2 && report.tasks[0].id == "read");
    }
}

MABA_TEST(AStopLeavesTheLastPinnedTaskOut) {
    NavRig rig;
    std::atomic<bool> cancel{false};
    rig.nav_options.cancel = &cancel;
    maba::RunnerOptions options;
    options.cancel = &cancel;
    options.retry_failed = 1;
    options.on_task = [&](const maba::TaskRunResult& r) {
        if (r.id == "cafe" && r.status == maba::TaskStatus::kSucceeded) cancel = true;
    };
    maba::TaskRunner runner(rig.Nav(), nullptr, options);
    const std::vector<maba::TaskSpec> tasks = {
        Task(R"({"id": "cafe", "order": 1, "steps": [{"action": "goto", "page": "shop"}]})"),
        Task(R"({"id": "record", "order": 2, "pin": "last", "retry": true, "steps": [{"action": "goto", "page": "mail"}]})")};
    const maba::RunReport report = runner.Run(tasks, {"cafe", "record"});
    CHECK(report.cancelled);
    CHECK(report.tasks.size() == 2);
    CHECK(report.tasks.size() == 2 && report.tasks[0].status == maba::TaskStatus::kSucceeded);
    CHECK(report.tasks.size() == 2 && report.tasks[1].id == "record" &&
          report.tasks[1].status == maba::TaskStatus::kCancelled);
}

MABA_TEST(SettingHintsAreParsedAndChecked) {
    const maba::TaskSpec t = Task(R"({"id": "t", "group_sequence": true, "settings": [
        {"key": "mode", "type": "bool", "default": false, "ui": "segmented"},
        {"key": "on", "type": "bool", "default": true, "ui": "group_switch", "group": "g"},
        {"key": "runs", "type": "int", "default": 0, "min": 0, "max": 3, "zero_is": "max", "group": "g"},
        {"key": "kind", "type": "choice", "default": "a", "choices": ["a", "b"], "ui": "segmented"},
        {"key": "stages", "type": "list", "default": ["1"], "choices": ["1", "2", "3"], "ui": "segmented", "min_items": 1},
        {"key": "rooms", "type": "list", "default": [], "choices": ["x", "y"], "ui": "checklist", "min_items": 2},
        {"key": "names", "type": "list", "default": [], "min_items": 9},
        {"key": "team", "type": "int", "default": 1, "min": 1, "max": 10, "ui": "segmented"}]})");
    CHECK(t.group_sequence);
    CHECK(t.settings.size() == 8);
    if (t.settings.size() == 8) {
        const auto& s = t.settings;
        CHECK(s[0].ui == "segmented" && s[0].group.empty() && s[0].zero_is.empty() && s[0].min_items == 0);
        CHECK(s[1].ui == "group_switch" && s[1].group == "g");
        CHECK(s[2].zero_is == "max" && s[2].group == "g" && s[2].ui.empty());
        CHECK(s[3].ui == "segmented");
        CHECK(s[4].ui == "segmented" && s[4].min_items == 1);
        CHECK(s[5].ui == "checklist" && s[5].min_items == 2);  // as many as there are choices
        CHECK(s[6].min_items == 9);                            // a free list has no upper end
        CHECK(s[7].ui == "segmented" && s[7].max == 10);       // an int has at most 10 segments
    }
    CHECK(!Task(R"({"id": "t"})").group_sequence);
    // One group may have one switch; two groups have one each.
    CHECK(maba::ParseTask(R"({"id": "t", "settings": [
        {"key": "a", "type": "bool", "default": true, "ui": "group_switch", "group": "g"},
        {"key": "b", "type": "bool", "default": true, "ui": "group_switch", "group": "h"}]})").ok);

    // Refused, each with its own text after the setting's place.
    const auto refused = [](const std::string& settings, const std::string& text) {
        const auto r = maba::ParseTask(R"({"id": "t", "settings": [)" + settings + "]}");
        const bool ok = !r.ok && r.error.rfind("task 't'", 0) == 0 && r.error.find(text) != std::string::npos;
        if (!ok) std::printf("  %s -> %s\n", settings.c_str(), r.ok ? "accepted" : r.error.c_str());
        return ok;
    };
    const std::string place = "task 't'.settings[0]: ";
    CHECK(refused(R"({"key": "k", "type": "bool", "default": true, "ui": "round"})", place + "unknown ui 'round'"));
    CHECK(refused(R"({"key": "k", "type": "bool", "default": true, "ui": "checklist"})", place + "ui 'checklist' is for a list"));
    CHECK(refused(R"({"key": "k", "type": "int", "default": 1, "min": 0, "max": 10, "ui": "segmented"})",
                  place + "ui 'segmented' is for an int with at most 10 values"));
    CHECK(refused(R"({"key": "k", "type": "int", "default": 1, "min": -2000000000, "max": 2000000000, "ui": "segmented"})",
                  place + "ui 'segmented' is for an int with at most 10 values"));
    CHECK(refused(R"({"key": "k", "type": "int", "default": 0, "min": 0, "max": 3, "ui": "segmented", "zero_is": "max"})",
                  place + "'zero_is' draws its own control and takes no 'ui'"));
    CHECK(refused(R"({"key": "k", "type": "list", "default": [], "ui": "segmented"})",
                  place + "ui 'segmented' is for a bool, an int, a choice or a list with 'choices'"));
    CHECK(refused(R"({"key": "k", "type": "choice", "default": "a", "choices": ["a"], "ui": "group_switch", "group": "g"})",
                  place + "ui 'group_switch' is for a bool"));
    CHECK(refused(R"({"key": "k", "type": "bool", "default": true, "ui": "group_switch"})",
                  place + "ui 'group_switch' needs 'group'"));
    CHECK(refused(R"({"key": "a", "type": "bool", "default": true, "ui": "group_switch", "group": "g"},
                     {"key": "b", "type": "bool", "default": true, "ui": "group_switch", "group": "g"})",
                  "task 't': group 'g' has more than one 'group_switch'"));
    CHECK(refused(R"({"key": "k", "type": "int", "default": 0, "min": 0, "max": 3, "zero_is": "min"})", place + "unknown zero_is 'min'"));
    CHECK(refused(R"({"key": "k", "type": "bool", "default": true, "zero_is": "max"})", place + "'zero_is' is for an int"));
    CHECK(refused(R"({"key": "k", "type": "int", "default": 1, "min": 1, "max": 3, "zero_is": "max"})",
                  place + "'zero_is' needs 'min' 0"));
    CHECK(refused(R"({"key": "k", "type": "int", "default": 1, "min": 0, "max": 3, "min_items": 1})", place + "'min_items' is for a list"));
    CHECK(refused(R"({"key": "k", "type": "list", "default": [], "min_items": -1})", "min_items"));
    CHECK(refused(R"({"key": "k", "type": "list", "default": [], "choices": ["1", "2", "3", "4", "5", "6", "7"], "min_items": 8})",
                  place + "'min_items' is above the number of choices"));
    CHECK(refused(R"({"key": "k", "type": "bool", "default": true, "group": 3})", "group"));
    CHECK(!maba::ParseTask(R"({"id": "t", "group_sequence": "yes"})").ok);
}

MABA_TEST(PinIsParsedAndRefusedWhereItCannotHold) {
    CHECK(maba::ParseTask(R"({"id": "a", "pin": "first"})").task.pin == maba::Pin::kFirst);
    CHECK(maba::ParseTask(R"({"id": "a", "pin": "last"})").task.pin == maba::Pin::kLast);
    CHECK(maba::ParseTask(R"({"id": "a"})").task.pin == maba::Pin::kNone);
    CHECK(!maba::ParseTask(R"({"id": "a", "pin": "middle"})").ok);
    CHECK(maba::ParseTask(R"({"id": "a", "pin": "middle"})").error == "task 'a': unknown pin 'middle'");
    CHECK(!maba::ParseTask(R"({"id": "a", "pin": "first", "after": ["b"]})").ok);
    CHECK(std::string(maba::ToString(maba::Pin::kNone)).empty());
    CHECK(std::string(maba::ToString(maba::Pin::kFirst)) == "first");
    CHECK(std::string(maba::ToString(maba::Pin::kLast)) == "last");
    const auto dir = std::filesystem::temp_directory_path() / "maba_pin_test";
    std::filesystem::remove_all(dir);
    std::filesystem::create_directories(dir);
    std::ofstream(dir / "a.json") << R"({"id": "a", "pin": "last", "steps": []})";
    std::ofstream(dir / "b.json") << R"({"id": "b", "after": ["a"], "steps": []})";
    const auto refused = maba::LoadTaskDir(dir);
    CHECK(!refused.ok);   // nothing can wait for a task that runs last
    CHECK(refused.error == "task 'b': 'after' names 'a', which is pinned last");
    std::ofstream(dir / "b.json") << R"({"id": "b", "steps": []})";
    CHECK(maba::LoadTaskDir(dir).ok);
    std::filesystem::remove_all(dir);
}

MABA_TEST(PinOrderMovesPinnedIdsAndKeepsTheRest) {
    const std::vector<maba::TaskSpec> tasks = {
        Task(R"({"id": "end", "pin": "last"})"), Task(R"({"id": "a"})"),
        Task(R"({"id": "start", "pin": "first"})"), Task(R"({"id": "b"})")};
    const std::vector<std::string> expected = {"start", "b", "a", "end"};
    CHECK(maba::PinOrder({"end", "b", "start", "a"}, tasks) == expected);
    // An id the data does not know stays where it is: the caller reports it.
    const std::vector<std::string> unknown = {"start", "ghost", "a", "end"};
    CHECK(maba::PinOrder({"ghost", "end", "a", "start"}, tasks) == unknown);
    CHECK(maba::PinOrder({}, tasks).empty());
}
