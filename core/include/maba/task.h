// SPDX-License-Identifier: AGPL-3.0-only
// SPDX-FileCopyrightText: 2026 MabaAssistantBlueArchive contributors
// Task definitions loaded from tasks/*.json (format: docs/PAGE_FORMAT.md, "Tasks").
// A task is a list of declarative steps; flow is data, not C++.
#pragma once

#include <chrono>
#include <filesystem>
#include <map>
#include <optional>
#include <string>
#include <vector>

#include "maba/color.h"
#include "maba/page.h"
#include "maba/task_order.h"
#include "maba/types.h"

namespace maba {

enum class StepAction {
    kGoto,            // navigate to `page`
    kReturnHome,      // navigate to the home page
    kWaitPage,        // wait until `page` is the current page
    kClick,           // click `templ` (waits until visible) or `point`; fails if never visible
    kClickIfPresent,  // like kClick but a missing template is not an error
    kWaitTemplate,    // wait until `templ` is visible
    kBack,            // back key
    kSleep,           // fixed pause (capped)
    kWaitStable,      // wait until the screen stops moving (bounded, a screen that never rests is not an error)
    kReadText,        // OCR on a region, the text is stored for `save`
    kReadNumber,      // OCR digits in `roi` (native-resolution crop) into `store`
    kClickColor,      // click colour blobs one by one (re-detected each time), up to `max`
    kClickText,       // OCR `roi`, click the first wanted text found; scroll with `point`->`to`
    kSave,            // write stored values to a JSON record under the data dir
    kSwipe,           // drag from `point` to `to`
    kWheel,           // mouse wheel at `point`, `notches` steps
    kIf,              // run `steps` when `when` holds, else `else_steps`
    kLoop,            // run `steps` up to `max` times; stops early when `until` holds
    kEach,            // for every value of a list setting: its `cases` entry, then `steps`
    kEnd,             // finish the task now (succeeded or skipped)
    kFail,            // fail the task with `message`
    kBreak,           // leave the innermost loop or each; a `message` is a warning in the result
    kScheduleRooms,   // schedule: look at the chosen locations, then run the best rooms (ScheduleSpec)
    kRemember,        // keep how `roi` looks now under the name `store` (for the `same` condition)
    kSubtract,        // `store` = stored number `minuend` - stored number `subtrahend`, never below 0
    kShare,           // inside kEach: `store` = this value's part of the stored number `minuend`
};

const char* ToString(StepAction action);

inline constexpr int kMaxStepRepeat = 50;
inline constexpr int kMaxSleepMs = 10000;
inline constexpr int kMaxStepTimeoutMs = 60000;
inline constexpr int kMaxLoop = 200;
inline constexpr int kMaxClickRetries = 5;
inline constexpr int kMaxStepDepth = 8;

// Task settings: declared per task with a type and a default; a run may override them.
enum class SettingType { kBool, kInt, kChoice, kList };

// Value as text: bool "true"/"false", int in decimal, choice as is; lists use `list`.
struct SettingValue {
    std::string scalar;
    std::vector<std::string> list;
    bool operator==(const SettingValue&) const = default;
};

struct SettingDef {
    std::string key;
    SettingType type = SettingType::kBool;
    SettingValue default_value;
    int min = 0, max = 0;              // kInt
    std::vector<std::string> choices;  // kChoice, and allowed list items when non-empty
    std::string description;
    std::string label_key;             // choice labels: strings[<label_key> + choice]
    // How the GUI draws the setting; nothing here changes what a run does.
    std::string ui;                    // "" | "checklist" (list) | "segmented" (bool, short int range,
                                       // choice, list with choices) | "group_switch" (bool: switches its
                                       // group on and off)
    std::string group;                 // settings with the same group are drawn in one block
    std::string zero_is;               // "" | "max" (int from 0: 0 is shown as "as many as possible")
    int min_items = 0;                 // list: the GUI warns below this many items; 0 = no warning
};

using TaskSettings = std::map<std::string, SettingValue>;

enum class ConditionKind { kSetting, kPresent, kAbsent, kColor, kNoColor, kValue, kFirstIteration, kSame };
enum class CompareOp { kEquals, kNotEquals, kContains, kLess, kLessEqual, kGreater, kGreaterEqual };

struct Condition {
    ConditionKind kind = ConditionKind::kSetting;
    std::string key;                   // setting key (kSetting), stored value name (kValue) or
                                       // remembered region (kSame: it looks as it did then)
    CompareOp op = CompareOp::kEquals;
    std::string text;                  // kSetting: compared value as text
    long long number = 0;              // kValue: compared number
    std::string number_setting;        // kValue: compare with this int setting instead
    bool first = true;                 // kFirstIteration: holds in the innermost loop's first round
    std::optional<TemplateRef> templ;  // kPresent, kAbsent
    std::optional<ColorSpec> color;    // kColor, kNoColor
    std::vector<Rect> rois_by_value;   // kColor, kNoColor: the area for the each value (1 = first)
    std::vector<Rect> rois_by_loop;    // kColor, kNoColor: the area for the innermost loop round (cycled)
    int min_count = 1;                 // kColor: at least this many blobs (0 always holds)
    std::vector<int> min_counts_by_outer_loop;  // kColor: min_count for the outermost loop round (cycled)
    int timeout_ms = 0;                // kPresent/kColor: keep looking this long (0 = one look)
};

// kScheduleRooms. Starts inside a schedule location and moves between locations with the arrow
// `next` (it goes round all of them). With the `prefer` setting on, it first looks at the 'all
// schedules' list of every chosen location (rooms done today, owned students per room) and then
// runs the rooms with the most owned students, as many as there are tickets; with it off it runs
// the rooms of the chosen locations in order. Locations are told apart by their name (OCR of
// `name_roi`, strings "<name_key>{value}").
struct ScheduleSpec {
    std::string locations_setting;  // list setting with the chosen locations
    std::string prefer_setting;     // bool setting: rooms by owned students across locations
    std::string name_key;           // strings key prefix of the location names
    std::string tickets;            // stored number with the tickets left (read_number before)
    Rect name_roi;
    Point next;
    TemplateRef open, list, info, start;  // 'all schedules' button and title, room dialog, start
    Rect ticket_roi;                      // tickets in the list ("4/7")
    std::vector<Point> rooms;             // click points, list order
    std::vector<Rect> card_rois, owned_rois, done_rois;  // per room, same order
    ColorSpec card, owned, done;          // a room exists / an owned student / done today
    // The room list is uncovered: bright pixels of its title (template matching ignores the dark
    // layer of a window over it). Empty = not checked.
    std::optional<ColorSpec> clear;
    std::optional<Point> tap_clear;       // a harmless point: closes windows that go on with a tap
};

// Which match a template click uses when several are visible.
enum class Pick { kBest, kTop, kBottom, kLeft, kRight };

struct Step {
    StepAction action = StepAction::kSleep;
    std::string page;                  // kGoto, kWaitPage
    std::optional<TemplateRef> templ;  // kClick, kClickIfPresent, kWaitTemplate; "{value}" in the
                                       // file name is replaced inside kEach
    std::optional<Point> point;        // kClick (fixed point), kSwipe (start)
    std::vector<Point> points;         // kClick: chosen by the innermost loop iteration (cycled)
    bool points_by_value = false;      // kClick: chosen by the innermost each value instead (1 = first)
    std::string rotate_setting;        // kEach: when this bool setting is on, one value per game day
    Point offset;                      // kClick, kClickColor, kClickText: added to the target
    std::optional<Point> retry_offset; // kClickColor: second try on a blob that stayed
    std::vector<std::string> texts;    // kClickText: wanted texts, first found wins
    std::string text_setting;          // kClickText: or take them from a list or choice setting
    std::optional<int> click_x;        // kClickText: click at this x instead (row buttons)
    std::string text_key;              // kClickText: look for strings[<key>] ("{value}" filled in)
    std::string file;                  // kSave: record path under the data dir ("{name}" = value)
    std::vector<std::string> values;   // kSave: stored numbers to write
    bool history = false;              // kSave: also append the numbers with a timestamp
    int max_scrolls = 0;               // kClickText: pages to scroll through
    Pick pick = Pick::kBest;           // kClick, kClickIfPresent
    std::optional<TemplateRef> expect; // after a click: wait for it, click again if it is missing
    std::optional<TemplateRef> expect_gone;  // after a click: wait until it left, or click again
    int retries = 2;                   // extra clicks when the screen did not react
    bool no_verify = false;            // kClick, kClickIfPresent, kBack: no reaction check
    std::optional<Rect> change_roi;    // reaction check: look only here (small changes)
    std::string on_page;               // kClick, kClickIfPresent: fail unless this page is shown
    std::optional<TemplateRef> require;  // kClick, kClickIfPresent: fail unless this is visible
    std::optional<ColorSpec> color;    // kClickColor
    // kClick, kClickIfPresent: a button found by its colour (the largest blob), not by its text,
    // so the same data works in every game language. Guard it like a fixed point.
    std::optional<ColorSpec> button;
    Point to;                          // kSwipe end, kClickText scroll end
    int duration_ms = 400;             // kSwipe
    int notches = 0;                   // kWheel: negative turns it towards the user
    std::optional<Rect> roi;           // kReadNumber, kClickText, kRemember
    std::string store;                 // kReadNumber, kSubtract, kShare: result name; kRemember: region name
    std::string minuend;               // kSubtract, kShare (`from`): the stored number to take from
    std::string subtrahend;            // kSubtract (`value`): the stored number taken away
    bool lenient = false;              // kReadNumber: read the number at the end of the text
    std::optional<int> at_most;        // kReadNumber: a larger number (either part of "a/b") is a
                                       // misread, e.g. a slash read as a digit; it is read again
                                       // (a label such as 'tickets 5/5' in front is dropped)
    int repeat = 1;                    // run the action this many times (1..kMaxStepRepeat)
    int sleep_ms = 0;                  // kSleep; also the pause after each repetition
    int timeout_ms = 5000;             // waits inside the step
    bool optional = false;             // a failure is reported in the result, the task continues
    bool commits = false;              // this step spends (confirms a sweep, starts a battle): once it
                                       // was reached, a failed task is not run a second time
    std::string count;                 // any step: this stored number grows by 1 each time the step
                                       // runs without failing (for the task's `summary`)
    bool quiet = false;                // optional: failing here is normal, nothing to report
    bool fuzzy = false;                // kClickText: a text of 4+ characters may differ in one
    std::optional<Condition> when;     // the step runs only when this holds (kIf: the branch test)
    std::optional<Condition> until;    // kLoop: checked before each iteration, stops when it holds
    int max = 1;                       // kLoop iterations, kClickColor clicks
    std::string max_setting;           // kLoop: take `max` from an int setting
    std::string max_value;             // kLoop: take `max` from a stored value (read_number)
    int max_adjust = 0;                // kLoop: added to the count (a stepper that starts at 1: -1)
    std::string setting;               // kEach: list setting
    std::vector<Step> steps;           // kIf (then), kLoop and kEach bodies
    std::vector<Step> else_steps;      // kIf
    std::vector<std::pair<std::string, std::vector<Step>>> cases;  // kEach: per value
    std::string message;               // kEnd, kFail, kBreak
    bool end_skipped = false;          // kEnd: report the task as skipped
    std::optional<ScheduleSpec> schedule;  // kScheduleRooms
};

inline constexpr int kDefaultTaskOrder = 1000;

// A task that stands at one end of every run, whatever order the player set: the reading before
// the run and the record after it. `order` decides among several tasks pinned to the same end.
enum class Pin { kNone, kFirst, kLast };
const char* ToString(Pin pin);   // "", "first", "last"

struct TaskSpec {
    std::string id;
    std::string name;
    std::vector<std::string> after;  // must run first; a failed one blocks this task
    // Should run after this one when both run (it gives AP they spend); an order the player set
    // that puts one of them first is only warned about, never changed.
    std::vector<std::string> prefer_before;
    int order = kDefaultTaskOrder;   // run order among tasks that do not depend on each other
    Pin pin = Pin::kNone;            // kFirst cannot have `after`; no task may name a kLast one in `after`
    std::string status;   // todo | wip | ready (informational)
    bool needs_ocr = false;
    std::vector<std::string> keep_popups;  // popups this task works in itself (not dismissed)
    bool retry = false;   // safe to run again after a failure: a second run cannot spend twice
    bool spends_ap = false;  // the task spends AP and stores what it used as the number `ap_used`
    std::string summary;  // logged when the task ends; "{name}" is a number the task read or counted
                          // (0 when it never did)
    std::vector<SettingDef> settings;
    bool group_sequence = false;  // GUI hint: the setting groups run in the order they are written
    std::vector<Step> steps;  // empty = not implemented yet (the runner skips it)

    TaskDef Order() const { return {id, after}; }
};

struct TaskLoadResult {
    bool ok = false;
    TaskSpec task;
    std::string error;
};

struct TaskSetLoadResult {
    bool ok = false;
    std::vector<TaskSpec> tasks;  // file-name order
    std::string error;
};

TaskLoadResult ParseTask(const std::string& json_text);
// Loads every *.json in `dir`, sorted by SortTasksByOrder. Fails on the first invalid file, a
// duplicate id, or an `after` that names a task pinned last.
TaskSetLoadResult LoadTaskDir(const std::filesystem::path& dir);

// Stable sort by `order`: ResolveOrder keeps this order among tasks whose dependencies are met,
// so `order` sets the run order without the blocking that `after` implies.
void SortTasksByOrder(std::vector<TaskSpec>& tasks);

// `order` with the pinned ids moved: those pinned first to the front, those pinned last to the
// back, each group and the rest keeping their relative order. Ids that `tasks` does not hold stay
// where they are.
std::vector<std::string> PinOrder(const std::vector<std::string>& order, const std::vector<TaskSpec>& tasks);

// Default values of every declared setting.
TaskSettings DefaultSettings(const TaskSpec& task);

// Overrides from JSON `{"<task id>": {"<key>": value, ...}, ...}` applied on top of the defaults.
// Unknown tasks or keys and values of the wrong type are errors. An empty text means no overrides.
bool ResolveSettings(const std::vector<TaskSpec>& tasks, const std::string& overrides_json,
                     std::map<std::string, TaskSettings>& out, std::string& error);

// Data checks against the page set: kGoto/kWaitPage pages exist, `after` ids exist, settings
// used by steps are declared.
std::vector<std::string> ValidateTasks(const std::vector<TaskSpec>& tasks,
                                       const std::map<std::string, PageDef>& pages);

}  // namespace maba
