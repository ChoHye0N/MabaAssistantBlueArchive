# Roadmap

Open items first; finished ones are kept below as a record of what was verified and when.

## Open
### M3: OCR-dependent tasks
- [ ] Other languages: Traditional Chinese and Thai (English is done, see below)
- [ ] Decide how the AP collected from the mailbox is spent (owner, later)
- [ ] Push campaign areas that are not cleared yet (grid maps: team movement per stage, from a written stage guide)
- [ ] Schedule by owned students (`schedule_rooms`): run in the game on 2026-11-13 with twelve locations (one look round, rooms with three owned students run, no list scrolling). Open: a run with the setting off, a planned room that no longer opens, unit tests of the step with fakes. Preferring particular students is not planned yet
- [ ] On hold: record the owned students. Reading the student list with OCR gave misreads and noise; it needs a dictionary of student names per language to correct them (see `assets/PROVENANCE.md`)
- [ ] Verify a sweep count above the AP, and a battle in a mission grid map

### GUI redesign (`docs/notes/gui-redesign.md`)
- [x] Light and dark theme (colour tokens, the bundled font, common control shapes) and the window frame: header with the tabs, profile, theme button, stop and start; one view per screen. Looked at in the running program in both themes at 1180x800 and 960x600 on 2026-12-18 (every tab, the pop-ups, the focus ring and the order of the Tab key, the switch of theme in an open window, adding, renaming and deleting a profile; the tasks and settings screens also in English)
- [x] Run order as one column on a rail: the steps fixed first and last (`pin` in the task data) with a switch each, and between them the list the player orders. Looked at in the running program in both themes at 1180x800 and 960x600 and in English on 2026-12-18 (a saved order that names fixed and unknown tasks, a new profile, a row chosen in each part, the switch, the list scrolled to its end, the order of the Tab key and the focus ring)
- [x] Task settings as blocks with bars, switches and the summary line; 임무 as two blocks in the order they run (batch sweep, then a sweep with the AP that is left), each with a switch and its own campaign condition. Looked at in the running program on 2026-12-19 in both themes, at 1180x800 and 960x600 and in English (the blocks side by side and one under the other, every bar pressed and reached with the keyboard, the typed count, the warning while no preset is chosen, a block switched off and the summary line following each change)
- [ ] 임무 with its two parts (written 2026-12-19, not run in the game yet): verify that the campaign tag of the mission page shows for the same campaigns as the mark on the campaign tile, and that it is in view again once the batch window has closed (the second part's condition is read there); one run with each part alone, and one with a part held back by its condition
- [ ] AP used by the four tasks that spend AP (commissions, scrimmage, event, missions; written 2026-12-19): each reads AP before its first spending step and before every way home after one. Scrimmage and an event sweep were right in a full run on 2026-12-20: the log, the record and the calendar all showed what the sweeps cost. Still open for commissions, missions and event battles: verify per task with one sweep that the log line `AP used N` and the task's result show what the sweep cost; that the reading before the way home is not covered (the reward window after an event battle, a result still closing). The region was checked on saved frames of a sub page and of the commission page only
- [x] Scrimmage with several academies (written 2026-12-19, `core/tests/scrimmage_tests.cpp`): run in the game on 2026-12-20 with all three academies at the most. The tickets were shared evenly, back from the stage list led to the academy list, the count in the stage window started at 1 for each academy, and the tickets read after a sweep were the new number
- [x] Run records in use (2026-12-19): every run that started leaves a record in `runs.json`, and the tasks screen shows the newest one as "마지막 실행" (credits and pyroxene changed, AP used, tasks done, skipped and failed). The old summary with its AP difference is gone; the log line and the notification take their figures from the record
- [ ] The tile and the log line after a real run (the tests feed the events as Core sends them; no run was made): the figures match what the run did, also after a stopped run
- [x] The 달력 tab (2026-12-19): one month of one account with each day's state, the chosen day's figures and task results, and the month as three charts or as a table; "달력에서 보기" on the tile opens the day of the newest run. Checked in the running program with made-up records only (both themes, Korean and English, 960x600, keyboard alone)
- [ ] The 달력 tab after real runs: the day, the figures and the charts match what the runs did, also across the server reset and with a second account
- [x] UI library changed (2026-12-19): the window frame, buttons, tabs, check boxes, drop-downs, fields, scroll bars and the tray icon come from one maintained library; the program's own shapes (card, block, switch, segmented bar, tag, badge) follow its radii (8, 4, 2 px) and 1 px outlines, and a filled shape no longer shows a seam between fill and outline. Looked at in the running program with made-up records (both themes, Korean and English, 1180x800 and 960x600, every tab, a task's settings, the profile pop-up and its question, the keyboard alone); the update notes window was drawn by a test only
- [ ] Verify in the running GUI: start, stop and the profile actions of the new header during a real run; the run-order list locked during a real run; a task dragged with the mouse in the new list (a fixed row takes no drop); the theme following a change of the Windows app mode while the window is open; a line of the log and a tool tip in both themes; the window on a 1366x768 screen

### M4
- [ ] Verify against MuMu 12, LDPlayer 9 and BlueStacks 5 (serials, back key, MaaTouch); faster capture channels later
- [ ] Verify the launch on real emulators: MuMu launcher rewrite, game activity, killing the emulator leaves no background VM
- [ ] Verify Steam not running or signed out; skip the animation at login too
- [ ] Unattended runs without the GUI open (Task Scheduler entry or start with Windows, tray)
- [ ] The HDR warning on a display with HDR on (the check answers "off" on a display without HDR), and what HDR does to the captured colours
- [ ] "Turn the PC off" after a real run: the shutdown command and its cancelling were run by hand on 2026-11-14, the question after a run was not
- [ ] A frozen game whose window stays (a closed game is started again, see below)
- [ ] Second try of a sweeping task (bounty, commissions, scrimmage, event, missions; written 2026-11-14): verify in the game that a failure before the confirm click is repeated and one after it is not; whether entering an event story stage spends AP before the sortie is open (since 2026-12-19 entering one is marked `commits`, so an event task that failed after it is not run a second time)
- [ ] Game started through Steam (written 2026-12-11): entering through the age rating, the opening movie and the title worked with the CLI on 2026-12-11 (3 taps) and in a full run on 2026-12-13 (9 taps; three were refused while another program held the foreground); verify the wait while the new window gives no picture (not met either time) and that a title screen met during a task is entered instead of backed out of
- [ ] A lost event battle (written 2026-12-11): verify in the game that a story stage or quest left uncleared stops its loop with a warning instead of being played again (checked on saved frames only)
- [x] Event story list: verified in a full run on 2026-12-13. Each of five picks dragged the list to its top (stopped on the drag that changed nothing) and down to the first 'Story' tag; the five open stages were played and the story ended once no tag was left
- [x] Quick craft: the start button is yellow when it can be pressed and a 'craft N times?' question follows; one craft was started in the game on 2026-12-17 and three at once on 2026-12-20 (Korean client)
- [ ] Quick craft: the result when materials are missing, two crafts at once, and 'claim all' while a craft is still going (the button is yellow then too; what it opens was not looked at). The question has no English template yet, so quick craft ends as skipped in the English client
- [ ] Unfinished battle at login (`popups/resume_battle.json`, written 2026-12-17 from saved frames): verify that the stop button leads to the main screen without another question; no English template yet
- [ ] Help window over the bounty list (written 2026-12-11): verify that the popup handler closes it with its X the next time it shows
- [ ] In a real run (written 2026-12-11): the order warning (`prefer_before`) and the start waits set in the GUI. Seen in a full run on 2026-12-13: the summary lines of bounty, scrimmage and the event, and six AP reads with `at_most` that gave the right numbers (no misread happened, so the rejection itself is still unit-tested only)
- [x] The run log file of the GUI (`data/logs/`): written from start to end of a real run on 2026-12-11 (game started through Steam, one task)
- [ ] See the notification at the end of a run (the run that raised it ended normally on 2026-11-14; the notice itself was not looked at), and the change of resources after a run that spends (two read-only tasks gave 0, 0, 0)
- [ ] Check the English UI in the running GUI (text length in the settings layout)
- [x] English game client: full template set and `strings/en.json`; every daily ran in the English client (2026-11-24 to 2026-11-29)
- [x] Stop key Ctrl+Alt+S: stopped a run from the GUI with the game in front, 2026-11-14 (not tried with the game run as administrator)
- [x] A game closed in the middle of a run: started again through Steam, and the failed task (`retry`) ran once more and succeeded, 2026-11-14 with the account record task
- [x] Program update from inside the program: a separate updater, packages per part (`docs/notes/updates.md`)
- [ ] Program update against a published release (checked 2026-11-13 with two local builds and a local feed)
- [ ] Resource update against a published `resources-*` release (checked 2026-11-13 with a local feed: newer pack installed, too-new pack refused, wrong checksum, entries outside the folders and data that does not load refused)

### Ideas from a survey of other tools (2026-11-14, not started)
Each needs a decision or a look at the real game first.
- [x] Start-up loading: no taps while 'Now Loading' shows, outside `max_taps`, at most 15 minutes (2026-11-24); whether a big patch download shows that text is **verify**
- [ ] A second slot a day for tasks that come back (cafe visitors change twice a day, **verify**)
- [ ] Tactical challenge: choose the opponent by level and rank read with OCR, stop at rank 1
- [ ] Cafe: invite by relationship rank or the starred list instead of names

## Open questions to verify in the real game
Game facts and their **verify** marks are in `docs/notes/game-structure.md`.
- Emulator: keycode 111 (ESCAPE) or 4 (BACK) for "back"?
- Is Japanese really supported by the Steam global client? (store sources disagree). The Japan server has no PC client and is out of scope.

## Done
### M-1: scaffold
- [x] AGPL-3.0-only license, README, docs
- [x] Portable core: `types.h`, `coords.h` (1280x720 normalization), `task_order.h` (dependency order), `IController`, `IOcr`, C ABI stub
- [x] Unit tests (`ctest`), presets for Linux dev and Windows MSVC
- [x] Privacy check (`tools/privacy_check.py`) and a pre-commit hook (`.githooks/`)
- [x] Task definitions for the six daily tasks, `languages.json`, asset folders

### M0: first end-to-end on one platform
- [x] Windows Steam controller behind `IController`: BitBlt and PrintWindow capture (selectable), real mouse input, normalize to 1280x720 (`core/src/platform/windows/`)
- [x] Template matching in Vision (OpenCV), ROI support (`vision.h`)
- [x] Template capture tool (`tools/template_capture.py`): screenshot -> crop -> mask -> save with metadata
- [x] Main-screen detection and "open mail" click as a smoke test (`maba_cli smoke`, unit-tested with a fake controller)
- [x] Run against the real Steam client at 100% display scale: templates captured, `maba_cli info`, `smoke --dry-run` and `smoke` pass with both capture methods (2026-11-02)
- [x] Templates rebuilt from 1920x1080 frames (full screen), normalized by Core itself; pixels that change between frames made transparent on 6 templates
- [x] Templates cut from 1920x1080 frames also fit frames of a 1493x840 window: 76 templates seen in both, best score median 0.993, lowest 0.958
- [x] Checked 1280 and 1600 wide windows, a maximized window, and the change of a window that does not fit

### M1: navigation + simplest tasks
- [x] Navigator: page graph, global popup handler, return-to-main, bounded GoTo (`navigator.h`, `popup.h`), unit-tested with scene fakes
- [x] Task engine: declarative steps, dependency-aware runner with recovery and stop (`task.h`, `task_runner.h`)
- [x] Mail claim, mission claim: steps written (`status: wip`)
- [x] Templates captured, popups handled, mail and missions run in the game

### M2
- [x] Run order from data (`order`), task settings declared in `tasks/*.json`
- [x] Step language: conditions, loops, each over list settings, colour blobs, swipes, click pick/offset/expect (`flow_tests.cpp`)
- [x] Task settings read by Core (`ResolveSettings`), passed by `MabaStart`/`--settings`, edited in the GUI
- [x] Cafe, schedule, circle, daily free package, shop, bounty, tactical challenge: steps written and run in the game on 2026-11-02 (`wip`; see the open items below)
- [x] Commissions (Base Defense, Item Retrieval): sweeps a set number of times, before AP spending (`wip`); run in the game on 2026-11-04 with the highest stage and 2 sweeps each; picking a stage by number is not verified
- [x] Run the tasks with tickets and rewards available, 2026-11-04: all of them with the reaction check on, bounty sweep confirmed by the owner
- [x] Battle pass rewards (`battle_pass`): mission points claimed in the game on 2026-11-11; level rewards claimed 2026-11-13; the paid channel is not verified
- [x] Show in the result when `optional` steps failed: a target that did nothing used to end as plain succeeded

### M3: OCR-dependent tasks
- [x] `IOcr` Python sidecar: RapidOCR on ONNX Runtime with PaddleOCR models, line-JSON protocol, restart and timeouts (`ocr_sidecar.h`, `ocr/server.py`)
- [x] Number parsing for OCR text (`ocr_text.h`), `read_number` step
- [x] Measure accuracy on labeled game crops, Korean on saved 1280x720 screenshots (`tools/measure_ocr.py`, `docs/notes/ocr-accuracy.md`)
- [x] Measure on native 1920x1080 crops; a 16 px margin around number crops (`read_number`)
- [x] AP spending as two tasks: event (Story stages with skipped scenes, then the highest 3-star Quest) and campaign missions
- [x] Scrimmage as its own task, before AP spending
- [x] Schedule locations chosen by name (12 locations, check boxes in the GUI)
- [x] Account record per UID: nickname, level, credits, pyroxene, AP with history (`account_info`); GUI tab "My info" with one box per record
- [x] Verified in live battles: AUTO/3x popups, event quest and bounty cleared with teams 1 and 2, sortie with an empty team refused
- [x] Verified live: defeat through hint to the lobby (AP back), pause and give-up dialogs, a run started in the middle of a battle, no tickets, not enough AP followed by mail
- [x] Verified live: sortie and an empty team with the repeated looks for a gone button
- [x] Batch sweep with a preset in the mission task: one real run (Hard, 2 stages) and an empty preset checked in the game

### M4
- [x] Emulator controller over ADB: raw/PNG screencap with probe, `input` or MaaTouch, CRLF repair, reconnect (`adb_controller.h`), unit-tested with a fake adb
- [x] Start the emulator when its device is missing, wait for the boot, start the game; close the game/emulator after the run (`emulator.h`, GUI "실행 준비", `maba_cli run --emulator`), unit-tested with fakes
- [x] Steam client: start through `steam://rungameid/<app id>` and wait for the window; close after the run (`steam_launch.h`, GUI "실행 준비" for Steam), unit-tested with fakes
- [x] Steam launch in the real client: app id, a window that opens minimized
- [x] `WM_CLOSE` opens the quit dialog, so closing ends the process after the timeout
- [x] Memorial lobby start animation skipped by back and `lobby_skip` (`docs/notes/game-options.md`)
- [x] C# GUI (WPF, HandyControls, CommunityToolkit.Mvvm) over the C ABI, scheduler keyed to the server reset (`gui/`, `schedule.h`)
- [x] GUI display language: Korean and English (`Strings.en.xaml`, setting with the Windows language as default), keys checked by `tools/check_ui_strings.py`
- [x] Schedule at a local clock time as an alternative to "reset + delay", with a warning close to the reset (`ClockSchedule`)
- [x] Language matrix + CI template check (`tools/check_templates.py`, `.github/workflows/ci.yml`)
- [x] CI: Windows build of Core and GUI; `release` workflow for a draft archive
- [x] Templates committed in `assets/`, so releases get them from the repository
- [x] New-version notice in the GUI
