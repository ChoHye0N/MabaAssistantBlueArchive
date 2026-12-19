# GUI redesign: pipeline layout, themes, calendar

Design of the GUI. Status on 2026-12-20: built, except section 9 (student roster), which is on hold and is not built without the owner's order. The owner chose the direction on mock-ups of every screen in both themes, revised them, and then corrected the running program (section 12); where the mock-ups and this note differ, this note and the program are right. Not run in the game yet: the mission task with its two blocks (6.4) and AP used as a number of the four tasks that spend AP (8.2); what has to be checked there is in `docs/ROADMAP.md`.

Words used here: the *middle list* is the part of the task list the player can reorder; a *fixed step* is a task pinned to the start or the end of a run; a *run record* is what the GUI keeps about one run; a *game day* starts at the server reset (04:00 KST).

## 1. Why

The owner reported three problems in the 숙제 (tasks) tab:

1. The settings of 임무 (campaign missions) are hard to understand. Two options look alike ("캠페인 중에만 실행", "캠페인 중에만 일괄 소탕"), three repeat each other ("소탕 단계", "소탕 횟수", "일괄 소탕 횟수"), and nothing says that the batch sweep runs first and the stage sweep gets the AP that is left.
2. "실행 전 재화 읽기" (resources before the run) is an ordinary row of the list. Once the player reorders the list it no longer runs first, and the name is then wrong.
3. "계정 기록" (account record) has the same problem at the other end.

On top of that the owner asked for a current look and decided, on 2026-12-18:

- Layout C of three proposals: the run order drawn as a vertical pipeline.
- The look follows the program icon.
- The window and its panels have the plain surfaces of a light and a dark Windows program, not the apricot and dark purple of the mock-ups; the colours of buttons, icons and other elements stay (same day, after the mock-ups).
- Light and dark mode.
- A 달력 (calendar) tab between 숙제 and 내 정보 that shows on which days dailies ran and what a run changed, with a calendar and graphs.
- AP is shown as the amount used only. A before/after difference of AP means nothing (cafe income, mail, purchases and regeneration refill it during a run).
- 내 정보 (my info) will later hold the owned students and their details. That part waits for an order.

## 2. Goals, non-goals, anti-goals

Goals:

- G1. A player can tell from the 임무 panel what will happen and in which order without reading documentation.
- G2. The first and the last reading of a run cannot be put in the wrong place.
- G3. The calendar answers three questions for any day: did dailies run, what failed or was skipped, what did the run change.
- G4. Light and dark themes share one layout. Text has a contrast of at least 4.5:1 against its background. Control borders, icons and marks that carry meaning have at least 3:1. Lines that only decorate (card outlines, the chart grid) are exempt.
- G5. The GUI stays driven by task data: a resource release can add or change a task's settings without a program release, as long as it uses controls the program knows. The texts are GUI strings and ship with the program, so a setting or group that is new in a resource release shows its English description or its id until the next program release.

Non-goals:

- The student roster (section 9 records the direction only).
- New dailies, or any change to what a task does in the game beyond section 6.4 and the AP readings of section 8.2.
- A chart library.
- Showing days from before this feature on the calendar. The history inside `accounts/<uid>.json` is not imported.
- A new layout for the 설정 (settings) and 로그 (log) tabs. They take the new colours, type and controls only.
- A picture or pattern behind the cards. The window ground is plain `bg`.
- A calendar for runs started with `maba_cli`. Core's part (sections 7 and 8.2) works there, the record does not.

Anti-goals (the result is wrong if any of these is true, even when it works):

- A view that names one task's setting keys in GUI code. Resources are released apart from the program, so such a view breaks on the next data change.
- AP shown as a before/after difference anywhere: screen, log, notification.
- Game images or game data shipped in the program or in the resources to get the look. Icons are drawn vector shapes.
- UID, nickname or resource values in a tracked file, or in any file this work adds other than `runs.json` in the profile folder. (The run log under the data root already holds every number Core reads; it stays as it is.)
- A state shown by colour alone.

## 3. Approaches

| Question | Considered | Chosen |
|---|---|---|
| Layout | A: two panes in the system's own style, closest to today's window. B: large cards with expressive shapes. C: the run order as a pipeline with a fixed start and end, details on the right. | **C**, by the owner. It is the only one that shows order as the main thing, and order is what problems 2 and 3 are about. |
| 임무 settings | (a) Rename and reorder the flat list. (b) A view written for this one task. (c) Grouping and control hints in the task data, drawn by the generic settings view. | **(c)**. (a) cannot show that block 1 runs before block 2. (b) is the first anti-goal. |
| Fixed first and last step | (a) The GUI pins two task ids. (b) A `pin` field in the task data that Core enforces. | **(b)**. Scheduled runs and the CLI get the same order, and no id sits in GUI code. |
| Run records | (a) Reuse the history in `accounts/<uid>.json`. (b) Core writes a record per run. (c) The GUI writes a record from the events it already receives. | **(c)**. (a) holds the values after a run only, no values before it and no task results. (b) adds a query to the C ABI for something only the GUI shows. |
| AP used | (a) AP before the run minus AP after it. (b) Sweeps times the stage's cost. (c) Each task that spends AP reads AP before its first spend and after its last. | **(c)**. (a) is ruled out by the owner. (b) needs the cost of every stage, which is not read today. |
| Themes | (a) Keep the UI library, replace its brushes with our tokens per theme, add our own styles for the parts that carry the look. (b) Change the UI library. (c) Write every control template by hand. | **(b)**, by the owner on 2026-12-19, after (a) was built. The button, tab and field templates written by hand for (a) showed the ground between a fill and its outline at 100 % display scale; the controls of a maintained library (WPF-UI) do not, and its neutral surfaces are the default greys chosen on 2026-12-18. Our own styles remain for the parts no library has. |

## 4. Look

### 4.1 Where it comes from

The program icon is a chibi drawing with silver-grey hair, a scarf that runs from dark plum to raspberry and ends in a heart, a blush-cream ground and a dusty plum outline instead of black. The GUI takes four things from it, on plain surfaces: the owner dropped the tinted grounds of the mock-ups (blush cream, aubergine) for the neutral greys of a light and a dark Windows program.

- Text and outlines tinted towards plum (`ink`, `muted`, `line2`) and a plum or pink selection (`sel`), instead of black and grey. The surfaces themselves (`bg`, `panel`, `raised`) and the lines drawn on them (`line`, `rule`) are neutral.
- One accent, the scarf's raspberry. One call-to-action colour, the amber of the eyes, used only for 시작 (start).
- Soft shapes with an outline: rounded rectangles with a 1 px line, for every card, button, tab, field, switch and tag. Nothing is pill-shaped or round (owner, 2026-12-18); the radii are in 4.3.
- The run-order rail is the scarf: its colour runs from `rail-a` at the top to `rail-b` at the bottom, with a rounded diamond on the first fixed step and a heart on the last. This is the one decorative element; everything else stays plain.

### 4.2 Colour tokens

Views never contain a colour value. They use these tokens through dynamic resources, so a theme change repaints the open window.

| Token | Role | Dark | Light |
|---|---|---|---|
| `bg` | window ground | `#202020` | `#F3F3F3` |
| `panel` | cards | `#2B2B2B` | `#FFFFFF` |
| `raised` | fields, segmented track, the day or bar under the pointer | `#333333` | `#EEEEEE` |
| `line` | card outline, dividers, chart grid | `#404040` | `#E0E0E0` |
| `rule` | outline of a box that has to be told from its neighbours: a day, a block, a chart | `#585858` | `#CBCBCB` |
| `line2` | control borders, switch off, chart baseline | `#8A7598` | `#917A89` |
| `ink` | text | `#F7EEF0` | `#36243A` |
| `muted` | secondary text | `#C4B1C4` | `#6B566B` |
| `accent` | selection, switch on, links, focus ring | `#F58FBB` | `#A03570` |
| `accent-ink` | text on `accent` | `#2A0F1E` | `#FFFFFF` |
| `sel` | selected row | `#3D2A43` | `#FBE3EE` |
| `amber` | fill of the 시작 button and of today's mark | `#F6C453` | `#F5BD3B` |
| `amber-ink` | text on `amber` | `#2B1D00` | `#2B1D00` |
| `amber-line` | outline of an `amber` fill | `#F6C453` | `#8F6400` |
| `good` | "done" icon | `#2BBF45` | `#008A17` |
| `bad` | "failed" icon, destructive button | `#F07A7B` | `#C9302F` |
| `bar` | chart bars | `#A07C9B` | `#A66E93` |
| `rail-a`, `rail-b` | ends of the rail | `#8E7BD0`, `#F06AA6` | `#5B4E9A`, `#C2377D` |

Measured on these values, in both themes: text (`ink`, `muted` and `accent` on `bg`, `panel`, `raised` and `sel`; `accent-ink` on `accent`; `amber-ink` on `amber`) is at or above 5.3:1. Borders and marks (`line2`, `accent`, `good`, `bad`, `bar`, `amber-line`, both rail ends, each on the surfaces it is drawn on) are at or above 3.0:1; the lowest is `line2` on the dark theme's `raised`, 3.06:1. `line` and `rule` carry no meaning and sit between 1.2:1 and 2:1; what they part is also apart by its place. `amber` itself is only 1.7:1 against the light theme's panels, so an amber fill always has the `amber-line` outline; in the dark theme the outline equals the fill. A token that changes has to be measured again.

`good` and `bad` never stand alone: each comes with an icon and a word ("완료", "실패").

### 4.3 Type and shape

- One family for everything, the owner's choice: **Pretendard**, in Medium (body, numbers, controls) and Bold (emphasis, tabs, the chosen segment, titles, headline numbers). The owner chose it on 2026-12-19 in the running program, after 경기천년제목 (the first choice, bundled until then), 경기천년바탕 and Malgun Gothic had been shown the same way. The two files are bundled as font resources and fall back to Malgun Gothic, then Segoe UI. The family's own figures differ in width (a 1 is narrower than a 0); it also holds figures of one width, and the 달력 screen, where amounts stand under each other, asks for those. The other screens keep the family's own figures.
- The files have no hinting, so nothing fits the strokes to the pixels of a screen at 100 % scale, and thin strokes come out grey at small sizes (seen with the first family, whose Light weight was stepped at 12 to 14 px). Body text is therefore Medium at 15 px and the lighter weights are not bundled. The files hold the Hangul syllables and the Latin letters, so English text uses the same family.
- The font files are third-party files under the SIL Open Font License 1.1 (bundling with a program allowed, the font itself not to be sold, a changed font may not keep the name): the notice and both README tables come with them. The static TrueType files of the release archive are bundled unchanged and add about 5 MB to a release.
- Sizes: 20 px for titles and headline numbers, 15 px for body, 13 px for captions and hints. No other sizes.
- Corner radii, one scale, taken from the UI library so that its controls and our shapes agree: 8 px for cards and pop-ups; 4 px for controls (buttons, fields, drop-downs, tabs), blocks inside a card, the track of a segmented bar, tags, badges, day cells, rail nodes and the track of the switch; 2 px for a part set inside a 4 px shape (a segment, the switch knob), meters and chart bars. The switch stays a rounded rectangle of our own: the library's has half-circle ends. Outlines are 1 px.
- No all-caps labels, no text in the chart's bar colour, no decorative animation. The only motion is the switch knob.
- A scroll bar has a column of its own beside what it scrolls, taken only while there is something to scroll. The library lays its bar over the content, where it hid the ends of lines (owner, 2026-12-19). On the calendar the month's bar stands in the gap between the two columns.
- What stands beside its like is a box of its own with a `rule` outline and a gap to the next: the days of the month, the charts, the parts of a day, the blocks of a task (owner, 2026-12-20, chosen among three designs in the running program; the faint `line` left the days looking like loose text). Rows of a table take turns on a `bg` ground instead, under a `line2` line below the column names.
- Keyboard focus is a 2 px `accent` ring with a 2 px gap, on every control including calendar days and chart bars. Three cases keep it a rounded rectangle that is fully visible: a control under 30 px (a check box) gets the ring with a smaller radius; a row of a list gets it inside its own bounds, because the list cuts off what a row draws outside; a number field gets it around the whole field.

### 4.4 Theme setting

New setting `Theme`: `"system"` (default, follows the Windows app mode), `"light"`, `"dark"`. It appears in 설정 as "테마: 시스템 설정 따름 / 라이트 / 다크". It is chosen there only: the sun/moon button the header had at first was removed (owner, 2026-12-19). The theme applies at start-up before the first window shows, and at once when changed.

Implementation frame: two token dictionaries (`Themes/Tokens.Light.xaml`, `Themes/Tokens.Dark.xaml`); the UI library's theme and control dictionaries, which style the stock controls (window frame, buttons, check boxes, drop-downs, text and number fields, scroll bars, tool tips); and one style dictionary (`Themes/Controls.xaml`) with our own shapes (card, block, switch, segmented bar, tag, badge, text styles) and a few styles that only set properties on top of a library style (the start button, the header tab). The theme service sets the library's accent from the token `accent`, then the library's theme, and swaps the token file: in the other order the accent-coloured parts of an open window keep the accent of the theme before (seen on 2026-12-19). Library controls keep the library's surface and text colours; only the accent is ours.

### 4.5 Wording

One word for one thing, in every string, and things of the game carry the game's own words as the Korean client shows them (owner, 2026-12-18). The program's current strings mix some of these; they are aligned when the screens are rebuilt.

| Thing | Korean term | Replaces |
|---|---|---|
| the newest run | 마지막 실행 | 최근 실행, 지난 실행 |
| as many as possible | 최대 | MAX, "0 = 가능한 만큼", 남은 횟수만큼 |
| mission stage | 단계 ("최고 단계", "단계별 횟수") | 스테이지 |
| AP spent | AP 사용 | 사용한 AP, AP 변화 |
| task results | 완료, 건너뜀, 실패 | 완료한 숙제, 건너뛴 숙제 |
| typing a number | 직접 입력 | 직접 정하기 |
| mark of a task that needs the text reader | OCR, as today (owner, 2026-12-18); the setting is "글자 인식 사용" with the note "OCR" | 글자 인식 필요, 글자 인식 사용 |
| a student's star grade | 등급, written ★5 | 성급, 5성 |
| exclusive weapon | 고유 무기, written ★2 Lv.40 | 전용무기 |
| bond | 인연 랭크 | 인연 |
| the four skills | EX 스킬, 기본 스킬, 강화 스킬, 서브 스킬 | bare EX, 기본, 강화, 서브 |
| equipment | the kind of each slot (모자, 헤어핀, 시계, ...) with its tier (T7) | 1번, 2번, 3번 |
| next scheduled run | 다음 예약 | 다음 예약 실행 |
| entry items | 티켓 | 입장권 |
| re-reading tasks and pages | 데이터 다시 읽기 | (kept) |

등급 was given by the owner. The other student terms were checked against the Korean wording of a community database, not on the game's own screens: verify them there when the roster is built.

A label holds no parentheses (owner, 2026-12-20). What explains it, a unit, a condition, the meaning of a number, is a note: it stands beside the label in 13 px and `muted` ("구매 횟수" with "1회 120 AP", "게임 시작 대기" with "초 단위"). The string table keeps it under the label's key with `.Note`, or as `SettingHint.<task>.<key>` for a setting of a task, and `tools/check_ui_strings.py` reports a label with parentheses. Notes are on setting labels, check boxes, entries of a drop-down, the name of a task, a description, the AP figure of the tile and the status text; one that does not fit beside its label moves under it as a whole, fades with a locked check box, and reaches a screen reader as the help text of the control. Sentences keep theirs: hints that are already small, log lines, questions, example names.

Descriptions say what the task does in one sentence. A description does not repeat what the controls below it already show.

## 5. Window frame

Default size 1180x800, minimum 960x600 (verify on a 1366x768 screen). The frame is the same on every tab:

```
+------------------------------------------------------------------------------------------+
| [icon] MABA   (숙제) (달력) (내 정보) (설정) (로그)        프로필 [기본 v] [...]          [중지] [시작] |
+------------------------------------------------------------------------------------------+
|                                                                                          |
|   screen of the chosen tab                                                               |
|                                                                                          |
+------------------------------------------------------------------------------------------+
| 준비됨                               다음 예약 내일 04:05    리소스 20261215.1    Core 0.6.0 |
+------------------------------------------------------------------------------------------+
```

- Tabs are rounded rectangles; the order is 숙제, 달력, 내 정보, 설정, 로그.
- 시작 and 중지 sit in the header, so a run can be started and stopped from any tab. 시작 is the only amber element.
- The profile selector is a drop-down. The button next to it opens the profile actions that exist today: rename, add (a copy of the current one), delete. A drop-down, because the number of profiles is open.
- The footer keeps today's status bar: status text (with a note where to look after a failure: "일부 숙제 실패", "로그 확인"), next scheduled run, resource version and program update (links when an update waits), Core version.
- "데이터 다시 읽기" (reload data) moves to 설정.
- On 설정 the fields that hold a choice or a number share one width (240 px), made for the longest choice in both languages; only paths take the whole row. A clock time is two short drop-downs, hour and minute, and the server reset shows its local time beside them.
- The window keeps the standard caption buttons, dragging and snapping. Whether the header is drawn inside the title bar or under it was left to the builder: it is under the title bar, which keeps the icon and the window title (so the header starts with the tabs), because at the minimum width the header does not fit beside the caption buttons.

## 6. 숙제 screen

```
+-- 실행 순서 ---------------- [순서 초기화] --+   +-- 임무 --------------------- [OCR] -----------------+
| <>  항상 맨 처음                      [on]  |   | AP로 임무를 소탕합니다.                              |
| |   재화 읽기                               |   |                                                      |
| #   :: [x] 카페                      완료   |   | 설정 요약                                            |
| #   :: [x] 스케줄                    완료   |   |   [1] 일괄 소탕 · 프리셋 1, 3 · 최대                 |
| #   :: [ ] AP 구매  청휘석             끔   |   |   -> [2] 남은 AP 소탕 · 최고 단계 · 최대             |
| ...                                         |   |                                                      |
| #   :: [x] 임무      (selected)      완료   |   | +- 1  일괄 소탕 ----------------------------- [on] -+ |
| ...                                         |   | |  프리셋           [ 1 | 2 | 3 | 4 | 5 | 6 | 7 ]    | |
| <3  항상 맨 끝                        [on]  |   | |                   게임 화면 왼쪽부터 센 번호        | |
|     계정 기록                               |   | |  여러 개일 때     [ 모두 실행 | 하루에 하나씩 ]     | |
+---------------------------------------------+   | |  단계별 횟수      [ 최대 | 1회 | 2회 | 3회 ]       | |
                                                  | |  실행 조건        [ 항상 | 캠페인 중에만 ]          | |
  <> diamond, <3 heart, # node, :: grip           | +----------------------------------------------------+ |
                                                  | +- 2  남은 AP 소탕 -------------------------- [on] -+ |
                                                  | |  단계             [ 최고 단계 v ]                   | |
                                                  | |  횟수             [ 최대 | 직접 입력 ]  [ 5 ]       | |
                                                  | |  실행 조건        [ 항상 | 캠페인 중에만 ]          | |
                                                  | +----------------------------------------------------+ |
                                                  |                                                        |
                                                  | 마지막 실행   12월 18일 04:05          [달력에서 보기] |
                                                  |   +600,000 크레딧   0 청휘석   370 AP 사용             |
                                                  |   16 완료   0 건너뜀                                   |
                                                  +--------------------------------------------------------+
```

The two blocks stand side by side when the pane is wide enough, and one above the other otherwise. Nothing is drawn between them: the numbers say which comes first (the arrow of the first version was removed by the owner on 2026-12-19; the summary line keeps its own).

(All numbers in the drawings of this note are made-up samples.)

### 6.1 Run-order list (left, about 360 px)

- Three parts in one card: the fixed first steps, the middle list, the fixed last steps. The fixed rows stay in view while the middle list scrolls; a list shorter than the card ends with the fixed last steps right under it, so no row stands apart.
- A fixed row has a caption ("항상 맨 처음" / "항상 맨 끝"), the task name, the short status and a switch. It has no grip, cannot be dragged and takes no drop. Which tasks are fixed comes from the data (section 7).
- A middle row has a grip, a check box, the name and the short status ("완료", "실패", "건너뜀", "실행 중", "끔" when not selected). Dragging works as today, inside the middle list only. "순서 초기화" puts the middle list back in the data's order.
- The rail runs through every row, beside the rows: a row's ground, its outline while a task is dragged over it and its focus ring do not cover it. A row's node is a small rounded square, filled when the task is on and hollow when it is off; the first fixed step at the top carries a rounded diamond and the last at the bottom a heart, filled and hollow the same way. The rail's colour runs from one end colour to the other by the row's place and is decoration: it carries no state. State is the status text.
- Clicking a row shows that task on the right, in whichever part the row is. During a run the list, the switches and the settings are locked as today.
- Keyboard: the three parts are visited from top to bottom, each as one stop for its row and one for the row's switch or check box; the arrow keys move inside a part.

### 6.2 Task detail (right)

Top to bottom: task name with its note, the "OCR" badge when it applies, the description, the warning box when the task has one, the summary line when the task has one (6.3), the settings, the task's own last result, and at the bottom of the pane the run-level tile "마지막 실행" with a link to the calendar. With no task chosen the pane shows the hint "숙제를 고르면 설명과 설정이 나옵니다" and the tile.

The tile shows the newest run record: credits and pyroxene changed, AP used, tasks done and skipped, and failed tasks when there are any. A value that was not read is shown as "–", never as 0. AP used is the sum of the numbers the run's AP-spending tasks reported; when one of them reported no number (8.2) the figure carries the note "일부만 읽음", and when none did it is "–".

### 6.3 Settings: one generic view with more controls

The settings view stays generic. It learns three things from the task data: groups, a few control hints, and whether the blocks run in sequence.

| In the task data | Drawn as |
|---|---|
| `bool` | a row with a switch |
| `bool` with `"ui": "segmented"` | two segments; their texts are the strings `Setting.<task>.<key>.off` and `.on` |
| `bool` with `"ui": "group_switch"` | the switch in the header of its group; while it is off the rest of the group is hidden |
| `int` | a number field with steppers |
| `int` with `"ui": "segmented"` | one segment per value, for at most 10 values. From 0 it is a count ("안 함", "1회", "2회", ...), from 1 a number; a value with a string `Setting.<task>.<key>.<n>` shows that instead (the places of 현상수배 by the game's names). Owner, 2026-12-19 and 20: what has few values is clicked, not typed |
| `int` with `"zero_is": "max"` | 0 is shown as "최대". Up to four other values: one segment each ("최대", "1회", "2회", "3회"). More: two segments "최대" and "직접 입력", and a number field from 1 that shows with the second |
| `choice` | a drop-down, or segments with `"ui": "segmented"` |
| `list` with `"ui": "segmented"` | one bar of segments, any number of them switched on; a segment shows the choice itself. For short choices such as numbers |
| `list` with `"ui": "checklist"` | a wrapping row of toggle buttons (rounded rectangles) with the labels from `label_key` |
| `list` | a text field, as today |

New fields of a setting, all optional:

- `group`: an id. Settings with the same group are drawn in one outlined block, in the order of the file. Blocks appear in the order of their first setting. Settings without a group come first, as plain rows.
- `zero_is`: `"max"` (the only value for now).
- `min_items` (list): when the group is on and fewer items are chosen, the block shows the string `SettingWarn.<task>.<key>`. It is a hint, not an error: Core still treats an empty list as "nothing to do".
- `ui`: `"segmented"` (bool, int, choice, list) and `"group_switch"` (bool) join `"checklist"`.

New field of a task: `group_sequence` (bool, default false). When true the blocks are numbered 1, 2, ... and share a line where there is room. Use it only when the blocks really run in that order.

GUI strings by key, with the usual fallbacks (a missing title shows the group id, a missing hint shows nothing): `SettingGroup.<task>.<group>` (block title), `SettingHint.<task>.<key>` (small text beside a label), `SettingWarn.<task>.<key>`.

Summary line (caption "설정 요약"), shown for a task with `group_sequence`:

- One step per block that is on and can do something, in the order of the blocks: the block's number badge, its title, then one part per setting of the block in the order of the file, joined with " · ". A block can do something when none of its settings is below its `min_items`. An arrow stands between two steps. Example: "1 일괄 소탕 · 프리셋 1, 3 · 최대 → 2 남은 AP 소탕 · 최고 단계 · 최대".
- The part of a setting is the first of these that exists: the text `SettingBrief.<task>.<key>.<value>`; the format `SettingBrief.<task>.<key>` with the value as the control shows it in `{0}` ("프리셋 {0}", "{0}단계"); for a `bool`, while it is on the text of its "on" segment (its label when it is a plain switch) and nothing while it is off; otherwise the value as the control shows it ("최대", "2회", a list joined with ", "). A group switch has no part, and an empty part is left out.
- With no step the line is the text `Tasks.SummaryNone` ("지금 설정으로는 아무것도 하지 않습니다.").
- The line is rebuilt on every change of a setting and is announced to screen readers as a live region. It wraps between two steps before it wraps inside one.
- A full sentence was drawn first and dropped: it needed a template per task and language and read slower than the blocks it described. The caption is not "실행 순서", because the list on the left carries that title.

A bar with one choice marks the chosen segment with an outline and bold text. A bar with several choices fills every chosen segment with `accent`. The two never look the same, so the player sees which kind a bar is. A toggle button of a check list stands alone: outlined while off, filled and with a check mark while on; the mark is drawn in the button's left padding, so the label stays in the middle and the button keeps its width.

As built:

- A plain row is label and control side by side with a line under them, as before. A row of a block is the label with its hint, and the control under it: a bar of seven segments would not fit beside a label in a block of 320 px.
- Blocks that run in sequence stand side by side while each of them gets 320 px; narrower than that they stand one under the other. A block keeps its own height, so one that is switched off is only its header. Blocks that are no sequence always stand one under the other.
- A bar never runs out of the pane: its segments wrap inside the track. The number field of "직접 입력" stands beside its bar and moves under it when the row is too narrow.
- Keyboard: Tab enters a bar or a check list once, the arrow keys move inside it (in both directions in a check list that wraps), Space chooses or switches the segment that has the focus, and Tab leaves for the next control.
- A segment is named with its setting for screen readers ("횟수: 최대"). The summary line is one text for them, the same line the eye reads, announced when it changes.
- While a run is going the settings are locked; the summary line stays readable.

Tasks that do not use the new fields look as they do now, in the new colours.

### 6.4 임무 with the new fields

Settings of `tasks/spend_mission.json`:

| Key | Type, default | Group | Control | Compared with today |
|---|---|---|---|---|
| `batch` | bool, `true` | batch | group switch | new |
| `batch_presets` | list of 1..7, `[]` | batch | one bar of seven segments (`ui` `segmented`), `min_items` 1, hint "게임 화면 왼쪽부터 센 번호" | new control; `label_key` and its seven strings in `strings/<lang>.json` go |
| `batch_rotate` | bool, `false` | batch | segments "모두 실행" / "하루에 하나씩", label "여러 개일 때" | same |
| `batch_runs` | int 0..3, `0` | batch | segments "최대", "1회", "2회", "3회", label "단계별 횟수" | same |
| `batch_only_campaign` | bool, `false` | batch | segments "항상" / "캠페인 중에만", label "실행 조건" | same |
| `sweep` | bool, `true` | sweep | group switch | new |
| `stage` | choice, `highest` | sweep | drop-down, label "단계" | same |
| `sweep_runs` | int 0..50, `0` | sweep | "최대" / "직접 입력" and a number, label "횟수" | same |
| `sweep_only_campaign` | bool, `false` | sweep | segments "항상" / "캠페인 중에만", label "실행 조건" | replaces `only_campaign` |

`group_sequence` is true. Block titles: "일괄 소탕", "남은 AP 소탕". Description: "AP로 임무를 소탕합니다." Warning under the bar: "프리셋을 하나 이상 골라야 실행합니다".

What changes in behaviour:

- Each block has its own condition. The task-wide `only_campaign` goes away; "only during a campaign" for the whole task is now both conditions set. A saved value of the removed key is dropped (the GUI only sends keys the data declares).
- Each block can be switched off without losing its values. `batch` starts on so that a profile with chosen presets keeps sweeping after the update; with no preset chosen the block does nothing and says so.
- Steps: the check on the campaign hub at the start is removed. The batch part runs when `batch` is on and its condition holds. The stage sweep runs when `sweep` is on and its condition holds; its condition uses the same campaign mark on the mission page as the batch part. When neither part may run, the task ends as skipped ("no campaign bonus now" or "nothing switched on").
- Verify in the game before the task data is released: the mark on the mission page shows for the same campaigns as the mark on the hub tile that `only_campaign` used, and it is in view again once the batch window has closed.

## 7. Fixed first and last steps

New optional field of a task: `"pin": "first"` or `"pin": "last"`. `account_before` gets `first`, `account_info` gets `last`. Their `order` numbers stay and decide among several tasks pinned to the same end.

Core:

- After the run order is resolved (the data's order or the player's, `ordered`), pinned tasks are moved: `first` tasks to the front, `last` tasks to the back, each group keeping its relative order. The player's order cannot move them.
- `last` tasks run after the second chances (`retry_failed`) of the other tasks, so the closing reading includes what a repeated task did. Today the account record runs before them.
- A pinned task that fails and is marked `retry` gets its second try right after itself, not at the end with the others. Both account tasks are marked `retry`, and a first reading repeated after the spending would no longer be a reading before the run.
- A stop ends the run as today: nothing runs after it, a `last` task included.
- Refused when the tasks load: a `first` task with `after`, and any task that names a `last` task in its `after`.
- `MabaGetTasks` reports `pin` for each task.

GUI:

- Fixed rows come from `pin`. Their on/off state is stored with the other selected tasks, and they are on in a new profile. `Order` of a profile never holds a pinned id; one found there is ignored.
- Korean label of `account_before` becomes "재화 읽기", because the caption already says when it runs. English: "Read resources".
- The task descriptions say what a switched-off fixed step costs: without both readings the calendar has no resource change for that run.

## 8. Run records and the 달력 screen

### 8.1 Run record

The GUI writes one record at the end of every run that started, also for a stopped run, a run with failures and a run that ended with an error, into `runs.json` in the profile folder (next to `settings.json` and `accounts/`, never in the repository). The file is a JSON array, newest last, at most 2000 records (the oldest are dropped), written through a temporary file like the settings.

```json
{
  "start": "2026-12-18T19:05:12Z",
  "end": "2026-12-18T19:24:40Z",
  "day": "2026-12-19",
  "uid": 0,
  "scheduled": true,
  "cancelled": false,
  "error": null,
  "before": { "credits": 0, "pyroxene": 0, "ap": 0 },
  "after": { "credits": 0, "pyroxene": 0, "ap": 0 },
  "ap_used": { "spend_event": 0, "spend_mission": null },
  "tasks": [ { "id": "cafe", "status": "succeeded", "message": "" } ]
}
```

- `day` is the game day: the local date at the moment of the last server reset before `start`, from the reset time in the settings. It is stored, not computed again later, so a changed setting or time zone does not move old runs.
- `before` and `after` are the numbers in the task events of the `first` and `last` pinned tasks that carry a `uid`. `uid` is null when neither read one. When the two UIDs differ, `before` is left out.
- `error` is the text of an error that ended the whole run (the game or the emulator did not start, the connection broke), otherwise null. Such a run can have no task result at all and is recorded all the same. A stopped run carries no error: Core reports a stop during start-up with an error text of its own, and the player stopped that run.
- A run that is still going when the program is closed is recorded as a stopped run with what it did so far.
- A file that cannot be opened when a run ends is left as it is and that run's record is not written (the log says so): its history is never replaced by one record.
- A start that never began (no task selected, Core not loaded, a scheduled start that could not begin) writes no record. That day reads "실행 안 함".
- `ap_used` holds, per task id, the value `ap_used` from that task's event (8.2): a number, or null when the task spent AP and the amount could not be read. A task that does not spend AP is absent.
- `tasks` holds every selected task with its final status and message, in run order.
- The record replaces `LastRun` in the settings file (removed, with its AP difference). `LastResults` stays.
- The line written to the log and the notification after a run becomes "이번 실행: 크레딧 {0}, 청휘석 {1}, AP 사용 {2}".
- "기록 삭제" on 내 정보 also deletes the run records of that UID; the question in the dialog already says that the history goes.

### 8.2 AP used

New step action `subtract`: `{ "action": "subtract", "from": "ap_start", "value": "ap_end", "store": "ap_used" }` stores `from` minus `value`, not below 0. When either number is missing nothing is stored. The stored name counts as known for `summary`.

The four tasks that spend AP (`commission`, `scrimmage`, `spend_event`, `spend_mission`) read AP from the top bar before their first spend (`ap_start`) and again before they return home (`ap_end`), then subtract. The readings are `optional`: a task never fails because of them. Where a task already reads `ap` for its own conditions, that stays.

New optional field of a task: `spends_ap` (bool), set on those four. For such a task Core always puts `ap_used` into the task's event: the stored number; 0 when the task ended without running a step marked `commits` (it spent nothing: skipped, nothing to do, failed before the first spend); null when a `commits` step ran and a reading is missing. Event values can therefore be null for this name. Without this rule "spent nothing" and "not read" would look the same.

Limits, stated on the screen where they matter: a task whose value is null contributes nothing and the figure of that run and day carries the mark "일부만 읽음"; AP refilled by a level-up inside a task makes the figure too small. Verify in the game: the AP region is readable at the end of each of the four tasks. Verify in the data: every spending step of the four tasks carries `commits`.

### 8.3 What a day shows

For one game day and one account:

- State, the first that applies: no run ("실행 안 함"); run error ("실행 오류": the day's latest run ended with `error`); stopped ("중지됨": the latest run was stopped); has failures ("실패 n": a task whose latest result that day is "failed"); all done ("완료 n"). Skipped tasks do not make a day bad. The latest result of a task that day counts, so a second run that repairs a failure makes the day good; one exception: a task that was done stays done when a later run of the day skips it or is stopped before it (the second run of a day finds most tasks with nothing left to do), while a later failure still counts.
- Credits and pyroxene: "before" is the first run's reading, "after" the last run's, and the difference is the **sum of each run's own difference**. With more than one run the panel says so ("실행 2회의 합계"), because the player may have played between runs.
- AP used: the sum over the day's runs, with the split by task.
- Runs without a UID belong to every account's calendar and show no resource numbers.

### 8.4 Screen

```
+-- 2026년 12월 ---- [<] [오늘] [>] ------ 실행한 날 17일 / 18일 --+  +-- 12월 17일 목요일 --------- 모두 완료 --+
|  일     월     화     수     목     금     토                   |  | 21:26에 시작, 19분 걸림                  |
|         1 v    2 v    3 v    4 v    5 v    6 !                  |  |                                          |
|       완료 16 완료 16 완료 15 완료 16 완료 16 실패 1            |  | AP 사용  420   임무 290, 이벤트 130      |
|  7 v    8 v    9 v   10      11 v   12 v   13 v                 |  |                                          |
|                     실행 안 함                                   |  | 재화     실행 전    실행 후    차이      |
|  ...                                                            |  | 크레딧   1,000,000  1,600,000  +600,000  |
|  v 모두 완료   ! 실패 있음   (오늘)      하루는 04:00에 바뀝니다 |  | 청휘석   1,200      1,290      +90       |
+-----------------------------------------------------------------+  |                                          |
+-- 날짜별 재화 변화와 AP 사용 ------------------ [그래프 | 표] --+  | 완료 16   카페, 스케줄, 서클 출석, ...   |
| 크레딧과 청휘석은 실행 전후의 차이, AP는 사용량입니다.          |  | 건너뜀 1  제조: 재료가 부족함            |
|                                                                 |  | 실패 0                                   |
| 12월 17일 (목)   +600,000 크레딧   +90 청휘석   420 AP 사용     |  +------------------------------------------+
| 크레딧            | 청휘석            | AP 사용                 |
| 이번 달 합계 ...  | 이번 달 합계 ...  | 이번 달 합계 ...        |
| [bars, zero line] | [bars, zero line] | [bars from zero]        |
+-----------------------------------------------------------------+
```

Calendar card:

- One month, weeks from Sunday. Each day is a box with the day number, a mark with a word ("완료 16", "실패 1", "실행 오류", "중지됨", "실행 안 함") and a visible selected state (`sel` ground, `accent` outline). Today's number sits on an amber rounded rectangle with the `amber-line` outline. Days after today are disabled and are flat `bg` fields without an outline.
- Header: previous month, "오늘", next month, and "실행한 날 n일 / m일" (m is the number of days of that month up to today).
- The line "하루는 04:00에 바뀝니다" shows the reset in local time, from the settings.
- A month without records says "이 달에는 실행 기록이 없습니다". With no record at all the screen says "아직 실행 기록이 없습니다. 숙제를 실행하면 이 달력에 표시됩니다."
- With records of more than one UID an account selector appears in the header (nickname from the account record, else the UID).

Day panel (right), each part from the AP line on in a box of its own: date and state, start time and duration of the latest run (and the number of runs when more than one), on a day in the state "실행 오류" the error that ended the run, the AP line, a plain table of credits and pyroxene with the rows 실행 전, 실행 후, 차이 (a column per resource: three number columns side by side do not fit the panel once a balance has nine or ten digits), then the lists of done, skipped and failed tasks, skipped and failed with their messages.

Chart card:

- Three small charts side by side, each in a box, over the days of the shown month: 크레딧, 청휘석, AP 사용. Never one chart with two scales. Every other week has a `bg` ground under the grid, so a bar can be matched to its week.
- Credits and pyroxene: bars from a zero line, up for a gain and down for a loss. AP 사용: bars up from zero, without a sign.
- One bar colour (`bar`); the selected day's bar is `accent` and has a short mark under it, so the selection does not rest on colour alone. Bars are thin (about 7 px, never above 24), with a 2 px radius at the outer end. The baseline is `line2`. The grid is hairline; ticks sit on round values, shortened by unit ("200만", "50만"; English "2M", "500K"). Each chart names its month total in text.
- A readout line above the charts shows date and the three values of the bar under the pointer or the keyboard focus. A click on a bar selects that day in the calendar. Days without a run have no bar.
- The switch "그래프 / 표" shows the same month as a table: 날짜, 크레딧, 청휘석, AP 사용, 결과. Every other row has a ground.
- Under each chart the first and the last day of the month name the direction of the days.
- Drawn with the framework's own shapes and panels. No chart library.

## 9. 내 정보 screen

Now: the account records in the new look, one strip per account with nickname, UID, level, AP (the current value, not a change), credits, pyroxene, the time of the last record and "기록 삭제".

Later, on hold: the list of owned students with their details. **Nothing of this is built or shipped, not even an empty list, until the owner orders it.** Recorded so that the screen has room for it:

- A table (학생, 등급, 레벨, 고유 무기, 스킬, 장비, 인연 랭크) with search, sorting and a filter ("고유 무기 보유 학생만"), and a detail panel for the chosen student with the four skills by name and the three equipment slots by kind and tier. The words are those of 4.5.
- The values of an account exist only in the game, so they are read from the game's student screens by a new task.
- Names, schools and pictures are the same for every player. Where they come from is open: only the player's own game screen, or files fetched from a community database onto the player's PC when the player turns that on. Either way nothing of it is shipped with the program or committed, and a fetched source gets a row in `assets/PROVENANCE.md`.

## 10. What changes where

| Part | Change |
|---|---|
| Core | `pin` (order, second chances, validation); step `subtract`; task field `spends_ap` and `ap_used` in the task event, null allowed; setting fields `group`, `zero_is`, `min_items`, the new `ui` values, task field `group_sequence`, all passed through `MabaGetTasks`; `MabaApiVersion` 7 with the GUI's expected version; tests in `task_tests.cpp` and `flow_tests.cpp` |
| Task data | `pin` on the two account tasks; settings and steps of `spend_mission`; AP readings, `subtract` and `spends_ap` in the four AP-spending tasks; the preset labels leave `strings/<lang>.json`; `config/resource.json`: new `version`, and `min_core` raised to the first program version that knows these fields |
| GUI | theme dictionaries, styles and fonts; frame with header and footer; run-order list; generic settings view; labels with a note beside them; run record store; 달력 view and view model; account strip; setting `Theme`; strings in Korean and English with the wording of 4.5 (`tools/check_ui_strings.py`) |
| Docs | `PAGE_FORMAT.md` (new fields and action), `ARCHITECTURE.md` (GUI, C ABI, task engine), `DECISIONS.md` (the owner's decisions of section 1), `ROADMAP.md`, both READMEs (feature rows, screenshot without personal data), third-party notices for the fonts |

## 11. Order of work

Each step leaves a program that works and can be released.

1. Tokens, styles, fonts, the frame and the theme setting; the existing screens in the new look.
2. `pin` in Core, data and GUI; the run-order list with the rail.
3. The settings controls, then 임무 with groups. Its live check spends AP: one sweep, with the owner's approval first.
4. `subtract`, `spends_ap` and the AP readings; run records; the "마지막 실행" tile.
5. The 달력 screen.
6. On hold: the roster (section 9).

The program release comes before the resources that use the new fields.

## 12. Decided, assumed, open

Decided by the owner: everything in section 1, the fixed steps of problems 2 and 3, and on the revised mock-up: rounded rectangles in place of pill and round shapes, the presets as one bar, one wording; then: the OCR badge keeps the text "OCR", things of the game carry the game's own words (등급, not 성급), and no picture behind the cards; on 2026-12-19: the UI library is changed to WPF-UI (section 3). On 2026-12-20, in the running program: the days, charts, day parts and blocks are boxes with an outline of their own (4.3, design B of three); small sets of values are clicked, not typed or dropped down: the places of 현상수배, the number of quick crafts, the opponent and the number of battles of 전술대회, the number of sweeps ("최대" or a number to type), the squad and the banner of 이벤트, the craft preset (6.3); the schools of 학원교류회 are picked by name, several at once; what explains a label is a note beside it, not a text in parentheses (4.5).

Calls made in this note, easy to overturn:

1. Fixed steps keep a switch and are on by default.
2. The campaign condition is per block; the task-wide one is removed.
3. `batch` starts on.
4. Old account history is not imported into the calendar.
5. The font family is bundled in two weights (Medium and Bold).
6. Profiles are a drop-down with a small menu.
7. The theme follows Windows until the player chooses.
8. Run records are written by the GUI; CLI runs are not recorded.
9. A day's difference is the sum of its runs' differences.
10. Window size 1180x800, minimum 960x600.
11. "실행 전 재화 읽기" is renamed "재화 읽기".
12. 시작 and 중지 move to the header; "데이터 다시 읽기" moves to 설정.
13. A run that ended with an error is recorded and gives the day its own state; a start that never began is not recorded.
14. `spends_ap`: an AP-spending task always reports a number or null, so "spent nothing" and "not read" differ.
15. A pinned task takes its second try at once.
16. The terms of 4.5, and the preset bar showing bare numbers in place of the labels "1번 (맨 왼쪽)" ... "7번".
17. The radius scale of 4.3 (the library's: 4 px on controls, 8 px on cards) and the two looks of a segmented bar (one choice, several choices).
18. GUI texts stay in the program (the limit stated in G5).
19. The switch stays our own shape, because the owner ruled out half-circle ends.
20. Tabs are radio buttons in the library's toggle-button style; the chosen one is filled with the accent.
21. Destructive buttons use the library's filled red button.
22. The tray icon and the notification at the end of a run come from a second small library (H.NotifyIcon.Wpf): the UI library's tray icon cannot notify.
23. Library controls keep the library's surface and text colours; only the accent is ours.

Open, for the owner, when the roster is ordered: where the students' common data and pictures come from.

Left to the builder: resource key names; class and file names; how the header meets the title bar; exact paddings; how the calendar and charts are composed from panels; the wording of English strings (they follow the client's English terms).

To verify (not asserted here): the notification at the end of a real run; the campaign mark on the mission page (6.4); the AP region at the end of the four tasks and `commits` on their spending steps (8.2). The layout at the minimum window size was looked at with the UI library in place on 2026-12-19 (960x600, both themes, Korean and English).
