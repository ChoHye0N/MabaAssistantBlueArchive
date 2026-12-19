# Tools

## All checks (`check_all.py`)
`python tools/check_all.py` runs what a change should pass before a commit and prints one line per check: Core tests (`ctest`), the local screenshot fixtures when present, the template matrix as CI sees it, GUI string tables, GUI theme tokens, the tool and OCR unit tests and the privacy scan. `--build` builds Core first, `--gui` also builds the GUI and runs its tests, `--preset` picks the CMake preset. Standard library only.

## Live checks in the game (`live_tour.py`, `record_frames.py`, `contact_sheet.py`, `replay_frames.py`)
For looking at the real game without spending anything; the rules are in the `ba-live-check` skill. They need numpy, Pillow and OpenCV, which the OCR environment has: run them with `ocr/.venv/Scripts/python`.

- `live_tour.py STEPS.json [--out captures/tour] [--page FILE] [--template FILE]`: runs a list of steps from a temporary copy of the data, records the screen and writes `sheet.png`. It refuses a click at a fixed point without `on_page` or `require`, and always ends on the main screen. `--page` and `--template` add data under test without touching tracked files.
- `record_frames.py --out DIR --cli PATH`: saves a normalized frame whenever the screen changed, while a run plays. `stop.flag` in the folder ends it.
- `contact_sheet.py DIR --out sheet.png`: the frames on one image with their names.
- `replay_frames.py "captures/run1/f*.png"`: the page and popups each frame is detected as. With `--template NAME.png --roi x,y,w,h` it reports where a template matches and how close the best other frame comes, to check that an anchor is unique.

Frames show the nickname and resources: they stay under `captures/` (gitignored).

## Template capture (`template_capture.py`)
Needs Python 3.10+ with tkinter and `pip install -r tools/requirements.txt`.

1. Take a normalized 1280x720 screenshot from the game with `maba_cli grab` (saved under `captures/`, gitignored). Any other 16:9 screenshot also works; it is scaled to 1280x720.
2. `python tools/template_capture.py captures/<file>.png`: left-drag selects the template, right-drag adds a mask over personal data (nickname, UID, friend list, mail contents), Ctrl+Z removes the last mask. Masked pixels are saved as transparent and are ignored by template matching.
3. Fill in task, element (file name `<task>_<element>.png`, lowercase and underscores), language (`common` for icons and layout, a language code for text) and optionally the game version, then Save. A preview shows exactly what will be written.

Templates go to `assets-local/<lang|common>/` (gitignored) by default; "save to assets/" puts them in the committed tree, so check `assets/PROVENANCE.md` first. Each template gets a `.json` beside it with the crop (`roi`, usable as an anchor ROI), masks, source client, game version, capture date and tool version. The source file path is not recorded.

Batch mode for scripted captures: `python tools/template_capture.py SHOT.png --crop x,y,w,h --mask x,y,w,h --task main_menu --element mail_icon`.

Tests: `python -m unittest discover tools/tests`.

## Template check and language matrix (`check_templates.py`)
Lists, per task and language, the templates the task needs (its steps including nested ones, the pages on its route from and back to `main_menu`, and all popups; `{value}` in a template name is expanded to every choice of the task's list settings) and whether each resolves like Core resolves it (`assets-local/<lang>`, `assets/<lang>`, `assets-local/common`, `assets/common`). Standard library only.

- `python tools/check_templates.py`: Markdown matrix plus the missing templates.
- `--committed`: ignore `assets-local/` (what CI sees). `--json`: machine-readable.
- `--strict`: exit 1 if a task with `"status": "ready"` misses a template in a confirmed language (CI runs this).

## GUI string tables (`check_ui_strings.py`)
`python tools/check_ui_strings.py` compares every `gui/Maba.Gui/Resources/Strings.<lang>.xaml` with the Korean baseline: missing or extra keys, duplicates, empty texts and `{0}` placeholders that differ. It also reports a label with a note in parentheses (the note has a key of its own), small print of the settings screen with two sentences in one line, and a line break the program would not keep (`xml:space="preserve"` is missing). Exit 1 on any problem (CI runs it). Standard library only.

## GUI theme tokens (`check_theme_tokens.py`)
`python tools/check_theme_tokens.py` reads the two colour token files in `gui/Maba.Gui/Themes/`: both have the same keys with `#RRGGBB` values, text on a surface reaches 4.5:1 and outlines and marks 3:1 (WCAG 2), a `Color` entry equals its brush, `Themes/Controls.xaml` and the views in `Views/` hold no colour value of their own, neither `#RRGGBB` nor a colour name (`Transparent` is not a colour), and `Themes/Controls.xaml` defines every control style the views rely on (`REQUIRED_STYLES`). Exit 1 on any problem (CI runs it). Standard library only.

## OCR accuracy (`measure_ocr.py`)
`ocr/.venv/Scripts/python tools/measure_ocr.py LABELS` runs the sidecar's engine over a label file and prints, per kind of sample, the exact reads, character errors, mean confidence and time per crop, then every miss. The label format is in the file's header. Labels point at screenshots, so keep them in `assets-local/`. Results: `docs/notes/ocr-accuracy.md`.

## Resource pack (`build_resources.py`)
`python tools/build_resources.py` writes `dist/MABA-resources-<version>.zip` (config, pages, popups, tasks, strings, assets) and `dist/resources.json` (version, the program version it needs, size, SHA-256). Version and `min_core` come from `config/resource.json`. The `resources` workflow runs it when started by hand and creates a draft pre-release `resources-<version>`; a published one is installed by the program itself (`docs/notes/updates.md`). Standard library only.

## Starting a release (`release.py`)
`python tools/release.py program X.Y.Z` sets the program version in the three files that hold it and the resource version and `min_core` in `config/resource.json`, commits, pushes and starts the `release` and `resources` workflows. `python tools/release.py resources` does the same for task data and templates alone. `--dry-run` shows what would happen and changes nothing. Both end with drafts on GitHub and print the commands that publish them; nothing is published by the script. `min_core` is decided from whether Core changed since the last program release (`--min-core` overrides it for a resource release). Only on the maintainer's order.

## Update packages (`build_update.py`)
`python tools/build_update.py PACKAGE_DIR --version X.Y.Z --out dist` splits an unpacked release into `MABA-<version>-app.zip` and `MABA-<version>-ocr.zip` and writes `update.json` (per part: version, file, size, SHA-256) for the program's own updater (`docs/notes/updates.md`). It also writes `ocr/part.json` into the release folder. `build_package.ps1` runs it; there is seldom a reason to run it by hand.

## Release archive (`build_package.ps1`)
`tools\build_package.ps1 -Version 0.1.0-beta.2` builds `dist\MABA-<version>-win-x64.zip` from a finished Core build and `ocr/.venv` with its models: self-contained GUI, embeddable Python, data files and templates. The archive holds one executable and the folders `bin/`, `data/`, `ocr/` and `docs/`; these tools sit in `data/tools/`, and `bin/maba_cli.exe` needs `--root ..\data`. `-Repository owner/name` turns on the new-version notice of the GUI. The `release` workflow runs it when started by hand and creates a draft.

## Privacy check (`privacy_check.py`)
`python tools/privacy_check.py` scans files that would be committed for emails, local user paths, tokens, keys and any personal terms listed in `.privacy-terms.local` (gitignored). `--staged` checks staged content only. Enable the pre-commit hook once per clone with `git config core.hooksPath .githooks`; it also requires the commit author email to be a GitHub noreply address.

## Commit and push rules (`git_rules.py`)
`tools/git_rules.py` is called by `.githooks/commit-msg` (subject format `type(scope): description`, no trailing period, max 100 chars, no AI attribution lines) and `.githooks/pre-push` (privacy scan, plus every new commit: message rules, noreply author/committer email, no force push). See `CONTRIBUTING.md`. `MABA_ALLOW_ANY_EMAIL=1` and `MABA_ALLOW_FORCE=1` are explicit, owner-only escapes.
