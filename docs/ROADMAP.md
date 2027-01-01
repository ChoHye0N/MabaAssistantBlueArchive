# Roadmap

What is open first, then what is done, with what was verified and when. Game facts and their **verify** marks are in `docs/notes/game-structure.md`.

## To verify in the game
A live check spends at most once (one sweep, one battle, one craft) and only with the maintainer's approval.

**AP spending**
- [ ] Missions: the campaign badge on the hub's missions card while only a Normal campaign runs, and a run that is skipped because there is no campaign
- [ ] AP used by commissions and event battles: with one sweep each, the log line `AP used N` and the task's result show what the sweep cost, and the reading before the way home is not covered (the reward window after an event battle, a result still closing). Scrimmage, an event sweep and missions were right on 2026-12-20
- [ ] A sweep count above the AP, and a battle in a mission grid map
- [ ] Second try of a sweeping task (bounty, commissions, scrimmage, event, missions; written 2026-11-14): a failure before the confirm click is repeated and one after it is not. Entering an event story stage is marked `commits`, because whether it spends AP before the sortie is not known
- [ ] Movie after an event story stage (written 2026-12-22 from one failed run and its log): back skips it and the run goes on to the quests
- [ ] Battle Complete over a bright battle map (written 2026-12-22, checked on saved frames only): with the title threshold at 0.85 the screen is closed like on a dark map
- [ ] Event banner with two or more events (changed 2027-01-02, checked on saved frames and with one event in the game): the box with the dots is seen and the chosen banner is opened
- [ ] A lost event battle (written 2026-12-11, checked on saved frames only): a story stage or quest left uncleared stops its loop with a warning instead of being played again

**Other tasks**
- [ ] Quick craft: the result when materials are missing, two crafts at once, and 'claim all' while a craft is still going (the button is yellow then too; what it opens was not looked at)
- [ ] Schedule by owned students (`schedule_rooms`): a run with the setting off, a planned room that no longer opens; unit tests of the step with fakes

**Start and windows**
- [ ] Unfinished battle at login (`popups/resume_battle.json`, written 2026-12-17 from saved frames): the stop button leads to the main screen without another question
- [ ] Game started through Steam: the wait while the new window gives no picture, and a title screen met during a task (entered, not backed out of). Entering through the age rating, the opening movie and the title worked on 2026-12-11 and 2026-12-13
- [ ] Steam not running or signed out; the memorial lobby animation at login (skipped elsewhere)
- [ ] Bounty in the two new locations, Road and Mansion (written 2027-01-02): a sweep there, once stages have 3 stars, and 'highest' finding a stage above the part of the list that shows first
- [ ] Help window over the bounty list (written 2026-12-11): the popup handler closes it with its X
- [ ] The order warning (`prefer_before`) and the start waits set in the GUI, in a real run
- [ ] HDR: the warning on a display with HDR on, and what HDR does to the captured colours
- [ ] Whether a big patch download shows the loading text

## To verify in the program
- [ ] During and after a real run: start, stop and the profile actions of the header; the locked run order; the tile "마지막 실행", the log line and the calendar against what the run did, also after a stopped run, across the server reset and with a second account
- [ ] The notification at the end of a run was raised on 2026-11-14 but not looked at; "turn the PC off" was run by hand only, the question after a run was not seen
- [ ] A task dragged with the mouse (a fixed row takes no drop); the theme following a change of the Windows app mode while the window is open; the window on a 1366x768 screen
- [ ] Program and resource updates against published releases. Checked 2026-11-13 with local builds and feeds: a newer pack installed, a too-new pack, a wrong checksum, entries outside the folders and data that does not load refused

## Emulators
- [ ] MuMu 12, LDPlayer 9 and BlueStacks 5: serials, MaaTouch, and whether keycode 111 (ESCAPE) or 4 (BACK) is "back" on every page
- [ ] The launch on real emulators: MuMu launcher rewrite, game activity, no background VM left after closing
- [ ] Faster capture channels

## Planned
- [ ] English templates for the quick craft question and the unfinished battle question: until then quick craft ends as skipped in the English client
- [ ] Traditional Chinese and Thai clients. Whether the Steam global client supports Japanese is open (store sources disagree)
- [ ] Push campaign areas that are not cleared yet (grid maps: team movement per stage, from a written stage guide)
- [ ] Unattended runs without the GUI open (Task Scheduler entry or start with Windows, tray)
- [ ] A frozen game whose window stays (a closed game is started again already)
- [ ] How the AP collected from the mailbox is spent (owner decides)

On hold, only on the owner's order:
- The owned students in 내 정보. Reading the student list with OCR gave misreads and noise; it needs a dictionary of student names per language (see `assets/PROVENANCE.md`)
- Total Assault and Limit-Release Showdown: they need AI or real gameplay

Ideas, each needs a decision or a look at the game first (2026-11-14):
- A second slot a day for tasks that come back (cafe visitors change twice a day, **verify**)
- Tactical challenge: choose the opponent by level and rank read with OCR, stop at rank 1
- Cafe: invite by relationship rank or the starred list instead of names

## Done
### Core and navigation
- [x] Portable core: 1280x720 normalization, dependency order, page graph, global popup handler, bounded navigation, task engine with recovery and stop; unit tests with fakes on Linux and Windows
- [x] Steam controller: BitBlt and PrintWindow capture, real mouse input, 100% display scale, 1280 and 1600 wide windows, full screen at 1920, a maximized window, the change of a window that does not fit (2026-11-02 to 06)
- [x] Templates cut from 1920x1080 frames normalized by Core; 76 of them also fit frames of a 1493x840 window (median 0.993, lowest 0.958)
- [x] Emulator controller over ADB and starting emulator and game, with a fake adb only (see "Emulators")
- [x] Steam launch in the real client, a window that opens minimized; closing ends the process, because `WM_CLOSE` opens the quit dialog
- [x] Start-up loading: no taps while 'Now Loading' shows, at most 15 minutes (2026-11-24)
- [x] A game closed in the middle of a run is started again, and the failed task ran once more (2026-11-14)
- [x] Windows no popup knows are closed during navigation (2026-11-16)

### Tasks (Korean client)
- [x] Step language: conditions, loops, colour blobs, swipes, OCR numbers; settings per task; run order from data
- [x] Every daily run with tickets and rewards available, 2026-11-04, with the reaction check on; commissions with 2 sweeps each (picking a stage by number is not verified)
- [x] AP spending: event (Story with skipped scenes, then Quest) and campaign missions; batch sweep with a preset (Hard, 2 stages) and an empty preset
- [x] Live battles: AUTO/3x popups, event quest and bounty with teams 1 and 2, an empty team refused, defeat back to the lobby (AP back), pause and give-up dialogs, a run started in the middle of a battle, no tickets, not enough AP followed by mail
- [x] Battle pass: mission points (2026-11-11) and level rewards (2026-11-13); the paid channel is not verified
- [x] Schedule by owned students with twelve locations, 2026-11-13: one look round, rooms with three owned students run, no list scrolling
- [x] Event story list, 2026-12-13: every pick searched the list from its top and the story ended once no tag was left
- [x] Scrimmage with all three academies, 2026-12-20: the tickets were shared evenly, the count in the stage window started at 1 for each, and the tickets read after a sweep were the new number
- [x] Missions, 2026-12-20: one batch sweep of a preset with one run per stage, the count, the AP used and the way home
- [x] Quick craft: one craft on 2026-12-17 and three at once on 2026-12-20, with the 'craft N times?' question
- [x] Summary lines, and AP reads with `at_most` that gave the right numbers, 2026-12-13 (no misread happened, so the rejection is unit-tested only)
- [x] Event quests that open one after the other, 2026-12-22: quests 4 to 10 were played in one run, each picked once the list had stopped moving after the battle before

### OCR and languages
- [x] OCR sidecar with RapidOCR; accuracy measured on saved and native crops (`docs/notes/ocr-accuracy.md`)
- [x] English client: full template set, every daily run in it (2026-11-24 to 29)
- [x] Language matrix and template check in CI (`tools/check_templates.py`)

### GUI
- [x] Tabs, profiles, task settings, My info with one box per account, display language Korean and English, schedule after the reset or at a clock time
- [x] Redesign (`docs/notes/gui-design.md`), looked at in the running program on 2026-12-18 to 20 in both themes, in Korean and English, at 1180x800 and 960x600 and with the keyboard alone: themes, the run order with fixed steps, the settings of a task as blocks and bars, the tile "마지막 실행", the calendar with made-up records, the settings screen in groups
- [x] Stop key Ctrl+Alt+S with the game in front, 2026-11-14 (not tried with the game run as administrator)
- [x] A log file per run (2026-12-11)

### Releases
- [x] CI: Linux tests, Windows build of Core and GUI, template and string checks; workflows that end in drafts
- [x] New-version notice, program update from inside the program, resources updated apart from it (`docs/notes/updates.md`)
