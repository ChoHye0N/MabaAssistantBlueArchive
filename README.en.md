[한국어](README.md) | **English**

<div align="center">

<img alt="MABA" src="docs/images/logo.png" width="400" height="400" />

# MABA

### Maba Assistant Blue Archive

Screen-recognition automation that works through the daily routine,  
from the cafe to the daily missions, in a fixed order

<br/>

[![Platform](https://img.shields.io/badge/Platform-Windows-128AFA?style=flat-square&logo=windows)](https://www.microsoft.com/windows)
[![C++](https://img.shields.io/badge/C%2B%2B-20-128AFA?style=flat-square&logo=cplusplus)](https://isocpp.org/)
[![Release](https://img.shields.io/github/v/release/ChoHye0N/MabaAssistantBlueArchive?style=flat-square&label=Release&color=FF6FA8&logo=github)](../../releases/latest)
[![License](https://img.shields.io/badge/License-AGPL--3.0--only-4FC3F7?style=flat-square&logo=gnu)](LICENSE)
[![Downloads](https://img.shields.io/github/downloads/ChoHye0N/MabaAssistantBlueArchive/total?style=flat-square&label=Downloads&color=FF6FA8&logo=github)](../../releases)

<br/>

[**Download**](../../releases/latest)
&nbsp;·&nbsp;
[Documentation](docs/ARCHITECTURE.md)
&nbsp;·&nbsp;
[Contributing](CONTRIBUTING.md)

</div>

---

## ✦ Overview

MABA is a Windows assistant that handles the repetitive daily tasks of Blue Archive.

It captures the game screen, recognizes the current state with image matching and OCR, and then performs each step with ordinary mouse input (ADB touch on emulators).

It never accesses game files, process memory or network packets. Only screen capture and ordinary input are used.

### Updates

Release builds ask GitHub at start whether something new exists. No game or account data is sent, and it can be turned off in the settings.

- **Program**: a new version shows as a link. Clicking it downloads and installs the version and starts the program again. **Program update** in the settings can make it download or install by itself.
- **Resources** (task data, page definitions, templates): newer ones are downloaded and applied at once, after their checksum and content were checked.

## ✦ Features

### 01. Collect

- Claim cafe income
- Invite and tap students
- Run schedules
- Circle attendance
- Claim campaign attendance rewards in the attendance book
- Claim the daily free package
- Claim finished crafting and quick crafting (choose the preset and the count)

### 02. Spend

- Shop bulk purchase
- Bounty (choose the location)
- Commission sweeps (Base Defense, Item Retrieval)
- Scrimmage (with several academies chosen, the tickets are shared among them)
- Event story and quests
- Campaign missions: batch sweeps (Normal, Hard presets), then a sweep with the AP that is left
- Tactical challenge: claim rewards and use tickets

### 03. Complete

- Claim mailbox rewards (including AP above the cap)
- Claim daily mission rewards
- Claim battle pass mission points and level rewards (during a season)
- Record resources per account

### Additional Features

| Feature | Description |
|:---|:---|
| Scheduled Execution | Scheduled runs after the server reset or at a set time each day |
| Game Launch | Starts the game (Steam or emulator) when it is off, closes it afterwards (optional). Waits without tapping while a loading screen shows on the way in; enters again when the game goes back to its title screen during a run |
| Recovery | Tries failed tasks once more at the end of a run (never after a sweep or a battle had already started); starts the game again through Steam when it closed during a run; an event story stage or quest left uncleared by a lost battle is not played again |
| Run Log | Saves each run's log in `data/logs/` (newest 30) and the screen at a failure in `data/captures/` (newest 100); sweep and event tasks end with one line on what they did (story stages and quests played, sweeps); the log can hold the UID, the screens the nickname and UID |
| Run Summary | Records each run: what it gained and spent in credits and pyroxene, the AP it used and the task results, shown as "Last run" on the Tasks tab (credits and pyroxene need both "Read resources" at the start and "Account record" at the end; a value that was not read is shown as "–") |
| Calendar | The Calendar tab shows how the run of each day went (done, failed, run error, stopped, not run), what that day changed in credits and pyroxene, the AP it used and each task's result; the month is shown as charts or as a table (a day changes at the server reset) |
| Notification | A Windows notification when a run ends |
| Stop Key | `Ctrl+Alt+S` stops a run from any window |
| After a Run | Closes the program or turns the PC off when a run ends (optional; turning the PC off can be cancelled for 60 seconds) |
| Popup Handling | Login notices, attendance, reward, battle result and help popups, handled by one global handler; notices it does not know (expiring items, network notices) are closed too, and the run goes on |
| Battle Automation | Keeps AUTO and 3x speed on in battles |
| Story Skip | Stories are only skipped, never read |
| Task Configuration | Turn each task on or off and set its details; a setting with few values is chosen with buttons; campaign missions sum up what the current settings will do in one line, "Settings summary" |
| Account Tracking | Nickname, level, credits, pyroxene and AP per account, shown on the My info tab (stored on this PC only) |
| Task Profiles | Save and switch sets of selected tasks, their settings and run order; Read resources and Account record stay at the start and the end of a run whatever the order (a switch turns each on and off); a task that gives AP (cafe, free package, AP purchase and others) moved behind the AP spending is reported in the log when the run starts |
| AP Purchase | Buy AP with pyroxene within a price limit and a count (off by default, runs only when selected) |
| Display Language | Program UI in Korean and English (**Display language** in the settings; defaults to the Windows language) |
| Theme | Light and dark themes (**Theme** in the settings; follows the Windows app mode by default) |
| Game Language | Korean and English game clients (**Game language** in the settings; the log says so when the game seems to be in another language) |
| Template Override | Custom screen-recognition templates |

## ✦ Architecture

```text
MabaAssistantBlueArchive/
│
├── gui/                # C# WPF Desktop Application
│   ├── Maba.Gui
│   └── Maba.Gui.Tests
│
├── core/               # C++20 Automation Engine
│   ├── include/maba    # Public Headers & C API
│   ├── src             # Controller, Vision, Navigator, Task Engine
│   │   └── platform/windows   # Screen Capture & Input (Windows only)
│   ├── apps            # Command-line Tool (maba_cli), Updater
│   └── tests           # Unit Tests
│
├── ocr/                # Python OCR Sidecar
├── tools/              # Template, Check & Live-check Tools
│
├── tasks/              # JSON Task Definitions
├── pages/              # Page Recognition Definitions
├── popups/             # Popup Recognition Definitions
├── assets/             # Recognition Templates
├── config/             # Language Configuration
├── strings/            # In-game Text Keys for Recognition
└── docs/               # Project Documentation
```

### Task-driven Architecture

The order, the steps and the settings of each task are declared in JSON files.

`order` sets the run order; `after` is used only where a failed task must block the next one.

Adding a task or changing the order needs no change to the engine code.

## ✦ Installation

### 1. Download

Download the latest archive from [GitHub Releases](../../releases/latest).

### 2. Extract

Unpack the archive into any folder.

| Location | Contents |
|---|---|
| `MabaAssistantBlueArchive.exe` | The program |
| `bin/` | Core library, command line tool |
| `data/` | Tasks, screen definitions, templates, template tools |
| `ocr/` | Python and models for OCR |

### 3. Run

Run `MabaAssistantBlueArchive.exe`.

> **Runtime Notice**
>
> The release package includes the .NET runtime, the Python runtime, the Korean OCR model and the screen-recognition templates, so nothing else needs to be installed. The OCR model of the English client is downloaded once, at its first use.
>
> Settings (selected tasks, task settings, order, profiles), account records and run records are stored in `%APPDATA%\MabaAssistantBlueArchive`. A new version is installed from inside the program or unpacked into a new folder; either way the settings carry over.

### Before Running

**The game and the PC**

- Run the game in a 16:9 window of at least 1280x720. A window that does not fit is changed to 1280x720 at the start of a run (can be turned off in the settings).
- Leave the mouse alone while MABA is running. If another window covers the game, MABA stops instead of clicking. Press `Ctrl+Alt+S` to stop a run.
- Turning HDR off in the Windows display settings is recommended. With HDR on, the captured screen can have other colours and recognition may fail; the log says so when MABA connects.
- Run the game and MABA with the same privilege level. If only the game runs as administrator, Windows blocks the input.
- Set up teams 1-4 for quests in advance.
- Starting with the game on its main screen is recommended.

**The program**

- Check the tasks to run on the Tasks tab. Clicking a task shows its description and settings on the right; drag the grip to change the order.
- Read resources at the start and Account record at the end keep their place and have a switch each.
- "Last run" at the bottom right shows what the newest run changed in credits and pyroxene, the AP it used and the task results. "Show in calendar" opens that run's day.
- On the Calendar tab, click a day to see its changes in credits and pyroxene, the AP used and the task results on the right; below, the month is shown as charts or as a table.
- To start the game automatically, use **Launch** in the settings. The Steam version is started through Steam; for an emulator, enter its executable and arguments. Scheduled runs use them too.
- Enter the names of students to invite exactly as the game shows them. Example: `Aru, Hina (Swimsuit)` in the English client, `아루, 히나(수영복)` in the Korean client

### Template Customization

The default screen-recognition templates cover the Korean and English clients. Set **Game language** in the settings to the language of the game client.

If recognition fails because of a different screen layout or UI, capture the templates again with the [template capture tool](tools/README.md).

Custom templates go in `assets-local/` (`data/assets-local/` in a release) and take precedence over the default templates.

When capturing, mask your nickname, UID, friend list and mail contents.

## ✦ Build from Source

### Requirements

- Windows 10 / 11
- Visual Studio 2022
- CMake
- vcpkg
- .NET 10 SDK
- Python 3.12

The Windows build needs the `VCPKG_ROOT` environment variable.

### Build Core

```bash
cmake --preset windows-msvc

cmake --build --preset windows-msvc

ctest --preset windows-msvc
```

### Build GUI

```bash
dotnet build gui/Maba.Gui -c Release

dotnet run --project gui/Maba.Gui.Tests -c Release
```

The second command runs the GUI tests. See the [GUI documentation](gui/README.md) for details.

### Set up OCR

```bash
python -m venv ocr/.venv

ocr/.venv/Scripts/python -m pip install -r ocr/requirements.txt
```

Core looks for Python in `ocr/.venv`, then the `ocr/python/` runtime bundled with a release, then `python` on PATH. See the [OCR documentation](ocr/README.md) for details.

### Linux Development

On Linux, the `linux-dev` preset builds and tests the platform-independent Core logic.

```bash
cmake --preset linux-dev

cmake --build --preset linux-dev

ctest --preset linux-dev --output-on-failure
```

Required packages: `cmake g++ nlohmann-json3-dev`. For the Vision tests, add `libopencv-dev` and use the `linux-opencv` preset.

## ✦ Open Source Libraries

MABA uses several open-source projects for screen recognition, OCR, JSON data handling and the user interface.

The copyright and license of each library follow that project's terms.

| Library | Version | Purpose | License |
|:---|:---|:---|:---|
| [OpenCV](https://github.com/opencv/opencv) | 4.12.0 | Image processing and screen recognition | Apache-2.0 |
| [RapidOCR](https://github.com/RapidAI/RapidOCR) | 3.10.0 | OCR text recognition | Apache-2.0 |
| [ONNX Runtime](https://github.com/microsoft/onnxruntime) | 1.31.1 | OCR model inference runtime | MIT |
| [PaddleOCR](https://github.com/PaddlePaddle/PaddleOCR) models | as fetched by RapidOCR 3.10.0 | Text detection and recognition models | Apache-2.0 |
| [JSON for Modern C++](https://github.com/nlohmann/json) | 3.12.0 | C++ JSON parsing and serialization | MIT |
| [WPF-UI](https://github.com/lepoco/wpfui) | 4.3.0 | WPF window frame, theme and UI controls | MIT |
| [H.NotifyIcon.Wpf](https://github.com/HavenDV/H.NotifyIcon) | 2.4.1 | Tray icon and notifications | MIT |
| [CommunityToolkit.Mvvm](https://github.com/CommunityToolkit/dotnet) | 8.4.2 | C# MVVM support | MIT |
| [Pillow](https://github.com/python-pillow/Pillow) | 12.3.0 | Template capture tool | MIT-CMU |
| [zlib](https://zlib.net/) | as built by vcpkg | OpenCV dependency | Zlib |
| [libpng](http://www.libpng.org/pub/png/libpng.html) | as built by vcpkg | OpenCV dependency | libpng-2.0 |
| [libjpeg-turbo](https://libjpeg-turbo.org/) | as built by vcpkg | OpenCV dependency | IJG AND BSD-3-Clause AND Zlib |
| [.NET Runtime](https://github.com/dotnet/runtime) | 10.0 | Runs the GUI (included in releases) | MIT |
| [Python](https://www.python.org/) | 3.12.10 | Runs OCR (included in releases) | PSF-2.0 |
| [Pretendard](https://github.com/orioncactus/pretendard) | 1.3.9 | GUI font (included in the repository and in releases) | SIL Open Font License 1.1 |
| MaaTouch | supplied by the user | Emulator touch (optional, not included) | Apache-2.0 |

### Third-party Notices

- The copyright of each library belongs to its authors and the rights holders of that project.
- The full license texts and copyright notices of each library are in [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).
- The OCR models (PaddleOCR) are Apache-2.0; the runtimes, libraries and Python packages included in releases are also listed with their notices in `THIRD_PARTY_NOTICES.md`.
- This software is based in part on the work of the Independent JPEG Group.

## ✦ Documentation

| Document | Description |
|:---|:---|
| [Architecture](docs/ARCHITECTURE.md) | System architecture |
| [Task Format](docs/PAGE_FORMAT.md) | Page, popup and task JSON format |
| [Roadmap](docs/ROADMAP.md) | Development roadmap |
| [Decisions](docs/DECISIONS.md) | Technical design decisions |
| [Notes](docs/notes) | Game structure and options, input and capture, updates, GUI design |
| [GUI](gui/README.md) | GUI build, tests and layout |
| [Tools](tools/README.md) | Template capture, checks and live checks in the game |
| [OCR](ocr/README.md) | OCR sidecar setup and languages |
| [Contributing](CONTRIBUTING.md) | Development and contribution guide |
| [Third-party Notices](THIRD_PARTY_NOTICES.md) | Open-source licenses and copyright notices |

## ✦ Contributing

MABA is an open-source project.

Bug reports, improvements and development contributions are welcome.

Please read [CONTRIBUTING.md](CONTRIBUTING.md) before contributing. It covers the commit format and the privacy check.

## ✦ License & Disclaimer

This project is licensed under the **AGPL-3.0-only** license.

Blue Archive and its related assets are the property of NEXON Korea Corp. and NEXON GAMES Co., Ltd. and are not covered by this project's license.

- MABA is an independent, unofficial fan-made project.
- The MABA name and the original artwork of its logo and icons are © 2026 ChoHye0N, the developer, and are not covered by this project's license. The character drawn in the logo (Chidori Michiru) belongs to NEXON Korea Corp. and NEXON GAMES Co., Ltd.
- Third-party libraries and their assets are subject to their respective licenses.
- MABA uses image recognition and ordinary input only; it never reads or modifies game memory, files or network traffic.
- Using automation software may violate the game's Terms of Service. Users are solely responsible for any consequences, including account restrictions.

See [LICENSE](LICENSE) and [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md) for details.

---

<div align="center">

[Back to Top](#maba)

</div>
