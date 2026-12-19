# GUI (C#, WPF)

`Maba.Gui/`: WPF app on .NET 10 with WPF-UI (window frame, theme and stock controls), H.NotifyIcon.Wpf (tray icon and notification) and CommunityToolkit.Mvvm (MVVM). It talks to Core only through the C ABI in `core/include/maba/maba_api.h` (`Native/NativeMethods.cs`, `Native/CoreClient.cs`).

## Build
1. Build Core first: `cmake --preset windows-msvc`, `cmake --build --preset windows-msvc`.
2. Install the .NET 10 SDK, then `dotnet build gui/Maba.Gui -c Release`. `MabaCore.dll` and its runtime DLLs (OpenCV) are copied from `build/windows-msvc/core/Release/`; pass `-p:MabaCoreDir=<dir>\` when Core was built elsewhere.
3. Run `gui/Maba.Gui/bin/Release/net10.0-windows/MabaAssistantBlueArchive.exe`. It uses its own data folder (`pages/`, `tasks/`, `config/`): `data/` beside the executable in a release, otherwise the first folder found upward from the executable (the repository). The folder in the Settings tab is used only when neither exists, because the settings file is shared by every copy of the program on the PC.

## Tests
`dotnet run --project gui/Maba.Gui.Tests -c Release` runs the tests of the GUI's plain classes (settings, theme choice, the run order), of the styles and of the screens (each one is loaded at the smallest window size) in the program's own resources, with a settings folder of their own (`MABA_SETTINGS_DIR`) and prints `N tests, M failed`; a word after `--` runs only the tests whose name, written `Class.Method`, contains it. `Maba.Gui.Tests/` is a console program with its own small runner (`TestRunner.cs`: `[TestCase]` on a public static method, `T.Check(condition)`), so no test package is needed. The tests borrow the program's `Application` object for its resources; its start-up (settings, main window, update check) never runs in the test host (`Host.App` in `TestRunner.cs`). `python tools/check_all.py --gui` and CI run it after the GUI build.

## Layout
- `Views/MainWindow.xaml`: the frame. Header with the tabs (tasks, my info, settings, log), the profile with its actions, stop and start; the screen of the chosen tab (`MainViewModel.SelectedTab`); the status bar.
- `Views/TasksView.xaml`, `AccountView.xaml`, `SettingsView.xaml`, `LogView.xaml`: one view per screen, all over `MainViewModel`. The tasks screen has the run order on the left, three lists in one column on a rail: the steps fixed first (a switch each), the list the player orders (a grip and a check box each), the steps fixed last. On the right it shows the chosen task (description, settings, last result) or a summary of the day.
- `Views/TaskSettingsView.xaml`: the settings of the chosen task, drawn from the task data alone: one template per kind of control (`SettingControl` in `ViewModels/SettingItemViewModel.cs`), plain rows, one block per `group` (`Views/SequencePanel.cs` puts blocks that run in sequence side by side, or one under the other when the pane is narrow) and the summary line (`ViewModels/TaskSummaryBuilder.cs`; `Views/LiveRegion.cs` has it read out when it changes).
- `Views/FocusRing.cs`: the keyboard focus ring for the UI library's stock controls (the program's own styles name it themselves). `Views/NumberFields.cs`: a number field that was emptied shows the saved number again. `Views/Converters.cs`: the value converters the views name.
- `Views/MainWindow.xaml.cs`: the tray icon, which exists only while the notification setting is on, and the notification at the end of a run.
- `ViewModels/RunOrder.cs`: splits the tasks into the fixed steps (`pin` from Core) and the middle list in a profile's order.
- `ViewModels/MainViewModel.cs`: task selection, connect/start/stop, Core events, the daily scheduler.
- `Services/SettingsStore.cs`: settings in `%APPDATA%\MabaAssistantBlueArchive\settings.json` (user profile, never the repository). With the environment variable `MABA_SETTINGS_DIR` set, that folder is used instead: a trial run then starts with default settings and without the account records.
- `Themes/Tokens.Dark.xaml`, `Tokens.Light.xaml`: the colour tokens of the two themes (`Maba.*` brushes). `Services/ThemeService.cs` merges the file of the theme in use, sets the UI library's accent colour from the token `Maba.Accent` and then the library's theme, and follows the Windows app mode while the setting `Theme` is `system`. Stock controls (buttons, check boxes, drop-downs, fields, scroll bars, the window frame) are the UI library's. `Themes/Controls.xaml`: the shapes of the program's own controls (`Maba.Card`, `Maba.Block`, `Maba.Switch`, `Maba.Segmented`, `Maba.Tag`, `Maba.Field` and so on), which take every colour from the tokens, and the styles that only set properties on a library style (`Maba.Button.Start`, `Maba.HeaderTab`); radii are 8, 4 and 2 px and outlines 1 px, the library's scale. `Themes/Fonts.xaml`: the text font (`Maba.Font`, three weights, three sizes); its files are in `Resources/Fonts/` and have their own terms (`THIRD_PARTY_NOTICES.md`).
- `ViewModels/AccountCard.cs`: one box per `accounts/<uid>.json`.
- Task profiles (`TaskProfile` in `Services/SettingsStore.cs`): selected tasks, their settings and their order; the run passes the order to Core (`"ordered": true`), which still runs `after` dependencies first.
- `Views/ConfirmDialog.xaml`: questions in the window's own style, without the system sound of a message box.
- `Views/MainWindow.xaml.cs`: the stop key (Ctrl+Alt+S, a global key held only during a run). `Services/PowerControl.cs`: turning the PC off after a run.
- `Services/UpdateChecker.cs`: the new-version notice; only in builds that got a repository name (`MabaRepository`).
- `Resources/Strings.<lang>.xaml`: UI text; task display names use `Task.<task id>`.

## Notes
The callback runs on a worker thread and must not call `MabaStart` or `MabaDestroy`. Behaviour: `docs/ARCHITECTURE.md`, "GUI".
