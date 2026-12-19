// SPDX-License-Identifier: AGPL-3.0-only
// SPDX-FileCopyrightText: 2026 MabaAssistantBlueArchive contributors
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Reflection;
using System.Text.Json.Nodes;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Maba.Gui.Native;
using Maba.Gui.Services;

namespace Maba.Gui.ViewModels;

public sealed record LogEntry(DateTime Time, string Level, string Message)
{
    public string TimeText => Time.ToString("HH:mm:ss");
}

// One entry of a drop-down. `Note` stands beside the label, smaller and paler.
public sealed record Choice(string Value, string Label, string Note = "")
{
    // The label and the note from the string table; a label without one has no note.
    public static Choice Of(string value, string key) => new(value, Strings.Get(key), Strings.Note(key));

    // What a screen reader says for the entry, and what typing in the drop-down looks for.
    public override string ToString() => Label;
}

public partial class MainViewModel : ObservableObject, IDisposable
{
    private const int MaxLogEntries = 2000;

    private readonly AppSettings _settings;
    private readonly SettingsStore _store;
    private readonly Dispatcher _dispatcher;
    private readonly ThemeService? _themeService;
    private readonly DispatcherTimer _scheduleTimer;
    private CoreClient? _core;
    private bool _connected;
    private string _connectedWith = "";
    private bool _runIsScheduled;
    private bool _initializing = true;

    public ObservableCollection<AccountCard> Accounts { get; } = new();
    public bool HasAccounts => Accounts.Count > 0;

    public MainViewModel(AppSettings settings, SettingsStore store, Dispatcher dispatcher, ThemeService? theme = null)
    {
        _settings = settings;
        _store = store;
        _dispatcher = dispatcher;
        ShowLastRun(_runs.Load().LastOrDefault());
        _controller = settings.Controller;
        _capture = settings.Capture;
        _fitWindow = settings.FitWindow;
        _adbPath = settings.AdbPath;
        _adbSerial = settings.AdbSerial;
        _adbScreencap = settings.AdbScreencap;
        _adbTouch = settings.AdbTouch;
        _maaTouchPath = settings.MaaTouchPath;
        _backKeycode = settings.BackKeycode;
        _startEmulator = settings.StartEmulator;
        _emulatorPath = settings.EmulatorPath;
        _emulatorArgs = settings.EmulatorArgs;
        _startGame = settings.StartGame;
        _closeGameAfter = settings.CloseGameAfter;
        _closeEmulatorAfter = settings.CloseEmulatorAfter;
        _steamStartGame = settings.SteamStartGame;
        _steamCloseGame = settings.SteamCloseGame;
        _gameStartWaitSeconds = Math.Clamp(settings.GameStartWaitSeconds, MinStartWait, MaxStartWait);
        _emulatorBootWaitSeconds = Math.Clamp(settings.EmulatorBootWaitSeconds, MinStartWait, MaxStartWait);
        _stopHotkey = settings.StopHotkey;
        _retryFailed = settings.RetryFailed;
        _notifyOnFinish = settings.NotifyOnFinish;
        _afterRun = settings.AfterRun is "exit" or "shutdown" ? settings.AfterRun : "none";
        _ocrEnabled = settings.OcrEnabled;
        _checkUpdates = settings.CheckUpdates;
        _autoUpdateResources = settings.AutoUpdateResources;
        _programUpdateMode = settings.ProgramUpdate is "download" or "install" ? settings.ProgramUpdate : "notify";
        _scheduleEnabled = settings.ScheduleEnabled;
        _resetHourUtc = Math.Clamp(settings.ResetHourUtc, 0, 23);
        _resetMinuteUtc = Math.Clamp(settings.ResetMinuteUtc, 0, 59);
        _delayMinutes = settings.DelayMinutes;
        _scheduleMode = settings.ScheduleMode == "clock" ? "clock" : "reset";
        _scheduleHour = Math.Clamp(settings.ScheduleHour, 0, 23);
        _scheduleMinute = Math.Clamp(settings.ScheduleMinute, 0, 59);
        _dataRoot = SettingsStore.ResolveDataRoot(settings.DataRoot);
        _uiLanguage = App.UiLanguages.Contains(settings.UiLanguage) ? settings.UiLanguage : "";
        _theme = ThemeChoice.Normalize(settings.Theme);
        _themeService = theme;
        if (theme != null) theme.SystemChanged += OnSystemThemeChanged;
        _gameLanguage = string.IsNullOrEmpty(settings.Language) ? "ko" : settings.Language;
        GameLanguageChoices = ReadGameLanguages(_dataRoot, _gameLanguage);
        if (settings.Profiles.Count == 0)
        {
            _startingProfile = new TaskProfile { Name = Strings.Get("Profile.Default") };
            settings.Profiles.Add(_startingProfile);
        }
        foreach (var p in settings.Profiles) AddProfileItem(p);
        _selectedProfile = settings.Profiles[Math.Clamp(settings.ActiveProfile, 0, settings.Profiles.Count - 1)];

        _scheduleTimer = new DispatcherTimer(TimeSpan.FromSeconds(30), DispatcherPriority.Background,
                                             (_, _) => { FollowGameDay(); CheckSchedule(); }, dispatcher);
        PropertyChanged += OnSettingChanged;
        Calendar = new CalendarViewModel(() => _runs.Load(), GameToday, AccountName, Strings.Find) { ResetNote = ResetNote() };
    }

    // The run-order list: the steps fixed first, the list the player orders, the steps fixed last.
    public ObservableCollection<TaskItemViewModel> FirstTasks { get; } = new();
    public ObservableCollection<TaskItemViewModel> MiddleTasks { get; } = new();
    public ObservableCollection<TaskItemViewModel> LastTasks { get; } = new();
    public IEnumerable<TaskItemViewModel> AllTasks => FirstTasks.Concat(MiddleTasks).Concat(LastTasks);
    public ObservableCollection<TaskProfile> Profiles { get; } = new();
    [ObservableProperty] private TaskProfile _selectedProfile;
    [ObservableProperty] private TaskItemViewModel? _selectedTask;
    // The screen in view: "tasks", "calendar", "account", "settings" or "log". Not a setting: the window opens
    // on the tasks.
    [ObservableProperty] private string _selectedTab = "tasks";
    // The calendar screen: the run records by game day.
    public CalendarViewModel Calendar { get; }

    // The screen reads the records when it comes into view.
    partial void OnSelectedTabChanged(string value)
    {
        if (value == "calendar") Calendar.Reload();
    }

    // The calendar on the day of the newest run (the link of the tile "마지막 실행").
    [RelayCommand]
    private void ShowCalendar()
    {
        if (SelectedTab == "calendar") Calendar.Reload();
        else SelectedTab = "calendar";
        Calendar.ShowNewest();
    }

    // Today as the game counts it: the day changes at the server reset, not at midnight.
    private DateOnly GameToday() =>
        GameDay.Of(DateTimeOffset.UtcNow, Math.Clamp(ResetHourUtc, 0, 23), Math.Clamp(ResetMinuteUtc, 0, 59), TimeZoneInfo.Local);

    // An account's nickname from its record, else its UID.
    private string AccountName(long uid)
    {
        var id = uid.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return Accounts.FirstOrDefault(a => a.Uid == id) is { Nickname.Length: > 0 } card ? card.Nickname : id;
    }

    // The local time of the next server reset: where clocks change for the summer, the hour changes too.
    private string ResetClock() =>
        GameDay.NextReset(DateTimeOffset.UtcNow, ResetHourUtc, ResetMinuteUtc, TimeZoneInfo.Local).ToString("HH:mm");

    private string ResetNote() => Strings.Format("Calendar.ResetNote", ResetClock());

    // Called with the timer. The server reset passed while the program was open: the calendar's
    // today moves on, and the reset time shown is worked out for the new day.
    private void FollowGameDay()
    {
        if (!Calendar.FollowToday()) return;
        Calendar.ResetNote = ResetNote();
        OnPropertyChanged(nameof(ResetLocalText));
    }
    public bool HasSelectedTask => SelectedTask is not null;

    partial void OnSelectedTaskChanged(TaskItemViewModel? value)
    {
        foreach (var t in AllTasks) t.IsShown = ReferenceEquals(t, value);
        OnPropertyChanged(nameof(HasSelectedTask));
    }
    // The newest run record as the tile "마지막 실행" shows it; null until a run was recorded.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasLastRun))]
    private LastRunTile? _lastRun;
    public bool HasLastRun => LastRun is not null;
    private readonly RunRecordStore _runs = new(RunRecordStore.DefaultPath);
    // The record of the run that is going; null between runs.
    private RunRecorder? _recorder;
    private IReadOnlyList<CoreTask> _coreTasks = Array.Empty<CoreTask>();
    // The profile made because the settings held none, until the task list has loaded for it once.
    private TaskProfile? _startingProfile;
    private bool _loadingTasks;
    public ObservableCollection<LogEntry> Log { get; } = new();
    public ObservableCollection<string> AdbDevices { get; } = new();

    public IReadOnlyList<Choice> Controllers { get; } = new[]
    {
        new Choice("steam", Strings.Get("Settings.Controller.Steam")),
        Choice.Of("adb", "Settings.Controller.Adb"),
    };
    public IReadOnlyList<Choice> CaptureMethods { get; } = new[]
    {
        new Choice("bitblt", "BitBlt"),
        new Choice("printwindow", "PrintWindow"),
    };
    public IReadOnlyList<Choice> ScreencapMethods { get; } = new[]
    {
        Choice.Of("auto", "Settings.Auto"),
        new Choice("raw", "Raw"),
        new Choice("encode", "PNG"),
    };
    public IReadOnlyList<Choice> TouchMethods { get; } = new[]
    {
        new Choice("adb", "adb input"),
        new Choice("maatouch", "MaaTouch"),
    };
    // Language names are written in their own language, so they read the same in every UI language.
    public IReadOnlyList<Choice> UiLanguageChoices { get; } = new[]
    {
        Choice.Of("", "Settings.UiLanguage.Auto"),
        new Choice("ko", "한국어"),
        new Choice("en", "English"),
    };
    // "system" follows the Windows app mode.
    [ObservableProperty] private string _theme;
    public IReadOnlyList<Choice> ThemeChoices { get; } = new[] { ThemeChoice.System, ThemeChoice.Light, ThemeChoice.Dark }
        .Select(t => new Choice(t, Strings.Get("Theme." + t))).ToArray();
    public bool IsDarkTheme => ThemeChoice.IsDark(Theme, ThemeService.SystemIsDark());

    partial void OnThemeChanged(string value) => ShowTheme();

    private void ShowTheme()
    {
        _themeService?.Apply(IsDarkTheme);
        OnPropertyChanged(nameof(IsDarkTheme));
    }

    // Windows reports on its own thread. Only "system" follows it.
    private void OnSystemThemeChanged() => _dispatcher.BeginInvoke(() =>
    {
        if (Theme == ThemeChoice.System) ShowTheme();
    });

    // The two parts of a clock time, by their place: the hour 7 is the item 7, "07".
    public IReadOnlyList<string> Hours { get; } = Enumerable.Range(0, 24).Select(n => n.ToString("00")).ToArray();
    public IReadOnlyList<string> Minutes { get; } = Enumerable.Range(0, 60).Select(n => n.ToString("00")).ToArray();

    public IReadOnlyList<Choice> ScheduleModes { get; } = new[]
    {
        new Choice("reset", Strings.Get("Schedule.Mode.Reset")),
        new Choice("clock", Strings.Get("Schedule.Mode.Clock")),
    };

    [ObservableProperty] private string _controller;
    [ObservableProperty] private string _capture;
    [ObservableProperty] private bool _fitWindow;
    [ObservableProperty] private string _adbPath;
    [ObservableProperty] private string _adbSerial;
    [ObservableProperty] private string _adbScreencap;
    [ObservableProperty] private string _adbTouch;
    [ObservableProperty] private string _maaTouchPath;
    [ObservableProperty] private int _backKeycode;
    [ObservableProperty] private bool _startEmulator;
    [ObservableProperty] private string _emulatorPath;
    [ObservableProperty] private string _emulatorArgs;
    [ObservableProperty] private bool _startGame;
    [ObservableProperty] private bool _closeGameAfter;
    [ObservableProperty] private bool _closeEmulatorAfter;
    [ObservableProperty] private bool _steamStartGame;
    [ObservableProperty] private bool _steamCloseGame;
    // Waits for a started game and emulator, in seconds (Core accepts 10..1800).
    public const int MinStartWait = 10;
    public const int MaxStartWait = 1800;
    [ObservableProperty] private int _gameStartWaitSeconds;
    [ObservableProperty] private int _emulatorBootWaitSeconds;
    [ObservableProperty] private bool _stopHotkey;
    [ObservableProperty] private bool _retryFailed;
    [ObservableProperty] private bool _notifyOnFinish;
    // Raised when a run ended and the player wants to be told: title, text, whether something failed.
    public event Action<string, string, bool>? RunNotice;
    [ObservableProperty] private string _afterRun = "none";
    public IReadOnlyList<Choice> AfterRunActions { get; } = new[] { "none", "exit", "shutdown" }
        .Select(m => new Choice(m, Strings.Get("AfterRun." + m))).ToArray();
    public string AfterRunHint => Strings.Format("Settings.AfterRunHint", PowerControl.ShutdownDelaySeconds);
    [ObservableProperty] private bool _ocrEnabled;
    [ObservableProperty] private bool _checkUpdates;
    [ObservableProperty] private string _updateText = "";
    private string _updateUrl = "";
    [ObservableProperty] private bool _autoUpdateResources;
    [ObservableProperty] private string _programUpdateMode = "notify";
    [ObservableProperty] private bool _programUpdatesSupported;
    public IReadOnlyList<Choice> ProgramUpdateModes { get; } = new[] { "notify", "download", "install" }
        .Select(m => new Choice(m, Strings.Get("UpdateMode." + m))).ToArray();
    private ProgramUpdate? _programUpdate;
    private bool _programBusy;
    [ObservableProperty] private string _resourceText = "";     // a waiting resource update (status bar link)
    [ObservableProperty] private string _resourceVersion = "";  // the installed pack (settings tab)
    [ObservableProperty] private bool _resourceUpdatesSupported;
    private ResourceUpdate? _resourceUpdate;
    private bool _resourceBusy;
    [ObservableProperty] private bool _scheduleEnabled;
    [ObservableProperty] private int _resetHourUtc;
    [ObservableProperty] private int _resetMinuteUtc;
    [ObservableProperty] private int _delayMinutes;
    [ObservableProperty] private string _scheduleMode;
    [ObservableProperty] private int _scheduleHour;
    [ObservableProperty] private int _scheduleMinute;
    [ObservableProperty] private string _scheduleWarning = "";
    [ObservableProperty] private string _dataRoot;
    [ObservableProperty] private string _uiLanguage;
    // The game client's language: templates, OCR and compared text. Offered when the data has
    // templates for it (the baseline language always). A run that sees another language says so.
    [ObservableProperty] private string _gameLanguage;
    public IReadOnlyList<Choice> GameLanguageChoices { get; }

    private static IReadOnlyList<Choice> ReadGameLanguages(string dataRoot, string current)
    {
        var choices = new List<Choice>();
        try
        {
            var root = System.Text.Json.Nodes.JsonNode.Parse(System.IO.File.ReadAllText(
                System.IO.Path.Combine(dataRoot, "config", "languages.json")));
            var primary = root?["primary"]?.GetValue<string>() ?? "ko";
            foreach (var l in root?["languages"]?.AsArray() ?? new JsonArray())
            {
                var code = l?["code"]?.GetValue<string>() ?? "";
                if (code.Length == 0) continue;
                var hasTemplates = new[] { "assets", "assets-local" }.Any(d =>
                    System.IO.Directory.Exists(System.IO.Path.Combine(dataRoot, d, code)) &&
                    System.IO.Directory.EnumerateFiles(System.IO.Path.Combine(dataRoot, d, code), "*.png").Any());
                if (code == primary || code == current || hasTemplates)
                    choices.Add(new Choice(code, l?["name"]?.GetValue<string>() ?? code));
            }
        }
        catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidOperationException)
        {
        }
        if (choices.Count == 0) choices.Add(new Choice(current, current));
        return choices;
    }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(StartCommand), nameof(StopCommand), nameof(RefreshDevicesCommand))]
    private bool _isRunning;

    [ObservableProperty] private string _statusText = "";
    [ObservableProperty] private string _statusNote = "";     // beside it, paler: where to look
    [ObservableProperty] private string _nextRunText = "";
    [ObservableProperty] private string _coreVersion = "";
    [ObservableProperty] private bool _coreAvailable;

    // Window title: "MABA (profile) - v0.1.3 - Steam" or "... - ADB (16384)". The profile shows only
    // when there are several, and a local emulator address drops its "127.0.0.1:" part.
    private static readonly string AppVersion =
        (Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "")
        .Split('+')[0];

    public string WindowTitle
    {
        get
        {
            var title = "MABA";
            if (Profiles.Count > 1 && SelectedProfile is { } profile) title += $" ({profile.Name})";
            if (AppVersion.Length > 0) title += $" - v{AppVersion}";
            if (IsAdb)
            {
                var serial = (AdbSerial ?? "").Replace("127.0.0.1:", "").Replace("localhost:", "");
                title += serial.Length > 0 ? $" - ADB ({serial})" : " - ADB";
            }
            else
            {
                title += " - Steam";
            }
            return title;
        }
    }

    public bool IsAdb => Controller == "adb";
    public bool IsSteam => Controller == "steam";
    public bool IsClockSchedule => ScheduleMode == "clock";
    public bool IsResetSchedule => !IsClockSchedule;
    public string ResetLocalText => Strings.Format("Settings.ResetLocal", ResetClock());

    public void Initialize()
    {
        CreateCore();
        LoadAccounts();
        _initializing = false;
        UpdateNextRun();
        _scheduleTimer.Start();
        ResourceUpdatesSupported = ResourceUpdater.Supported(DataRoot);
        ProgramUpdatesSupported = ProgramUpdater.Supported;
        if (ProgramUpdater.TakeStatus() is { } status)
        {
            if (status.Ok)
            {
                AddLog("info", Strings.Format("Program.Updated", status.Version));
                _ = ShowUpdateNotesAsync(status);
            }
            else
            {
                AddLog("warn", Strings.Format("Program.UpdateFailed", status.Version, status.Error));
            }
        }
        ResourceVersion = ResourceUpdater.InstalledVersion(DataRoot);
        if (CheckUpdates) _ = CheckForUpdateAsync();
        if (CheckUpdates) _ = CheckResourcesAsync(manual: false);
    }

    // Resources are small and follow the game's UI changes, so by default a newer pack is installed
    // at once; with the setting off it waits behind a link. Never while tasks run.
    private async Task CheckResourcesAsync(bool manual)
    {
        if (_resourceBusy || !ResourceUpdatesSupported) return;
        _resourceBusy = true;
        try
        {
            _resourceUpdate = await ResourceUpdater.CheckAsync(DataRoot);
            if (_resourceUpdate is not { } update)
            {
                ResourceText = "";
                if (manual) AddLog("info", Strings.Get("Resource.UpToDate"));
                return;
            }
            if (update.NeedsProgram)
            {
                ResourceText = "";
                AddLog("warn", Strings.Format("Resource.NeedsProgram", update.Version, update.MinCore));
                return;
            }
            if (AutoUpdateResources || manual) await ApplyResourcesAsync();
            else ResourceText = Strings.Format("Resource.Available", update.Version);
        }
        finally
        {
            _resourceBusy = false;
        }
    }

    private async Task ApplyResourcesAsync()
    {
        if (_resourceUpdate is not { } update) return;
        if (IsRunning)
        {
            ResourceText = Strings.Format("Resource.Available", update.Version);  // after the run
            return;
        }
        // Core checks the new data before anything is replaced.
        var error = await ResourceUpdater.ApplyAsync(update, DataRoot, staging =>
        {
            try
            {
                using var probe = new CoreClient(staging, _settings.Language, false);
                return probe.LastError;
            }
            catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or InvalidOperationException
                                          or BadImageFormatException)
            {
                return e.Message;
            }
        });
        if (error.Length > 0)
        {
            AddLog("warn", Strings.Format("Resource.Failed", update.Version, error));
            return;
        }
        _resourceUpdate = null;
        ResourceText = "";
        if (!IsRunning) CreateCore();
        ResourceVersion = ResourceUpdater.InstalledVersion(DataRoot);
        AddLog("info", Strings.Format("Resource.Updated", ResourceVersion));
    }

    [RelayCommand]
    private async Task UpdateResources()
    {
        if (_resourceUpdate is not null && !_resourceBusy)
        {
            _resourceBusy = true;
            try
            {
                await ApplyResourcesAsync();
            }
            finally
            {
                _resourceBusy = false;
            }
            return;
        }
        await CheckResourcesAsync(manual: true);
    }

    // Once after the program updated itself: what the new version brought, from its release notes.
    // Without the notes (offline, no such release) the log line is all there is.
    private async Task ShowUpdateNotesAsync(UpdateStatus status)
    {
        if (await ReleaseNotes.FetchAsync(status.Version) is not { } notes) return;
        // The window opens over the main window, which may still be on its way up.
        for (var i = 0; i < 50 && System.Windows.Application.Current.MainWindow is not { IsLoaded: true }; i++)
            await Task.Delay(200);
        if (IsRunning || System.Windows.Application.Current.MainWindow is not { IsLoaded: true }) return;
        Views.UpdateNotesDialog.Show(notes, status.From);
    }

    // A new program version shows as a link. A release that can update itself (it has the updater
    // and the release offers update packages) installs from the link; otherwise the link opens the
    // release page, as before.
    private async Task CheckForUpdateAsync()
    {
        if (await UpdateChecker.CheckAsync() is { } notice)
        {
            _updateUrl = notice.Url;
            UpdateText = Strings.Format("Update.Available", notice.Version);
        }
        if (!ProgramUpdatesSupported || await ProgramUpdater.CheckAsync() is not { } update) return;
        _programUpdate = update;
        UpdateText = Strings.Format("Update.Available", update.Version);
        if (ProgramUpdateMode == "notify") return;
        if (!await DownloadProgramAsync()) return;
        if (ProgramUpdateMode == "install" && !IsRunning) InstallProgram();
    }

    private async Task<bool> DownloadProgramAsync()
    {
        if (_programUpdate is not { } update || _programBusy) return false;
        _programBusy = true;
        try
        {
            UpdateText = Strings.Format("Update.Downloading", update.Version);
            var error = await ProgramUpdater.DownloadAsync(update);
            if (error.Length > 0)
            {
                AddLog("warn", Strings.Format("Program.UpdateFailed", update.Version, error));
                UpdateText = Strings.Format("Update.Available", update.Version);
                return false;
            }
            UpdateText = Strings.Format("Update.Ready", update.Version);
            return true;
        }
        finally
        {
            _programBusy = false;
        }
    }

    // Hands over to the updater and closes the program; the updater starts it again.
    private void InstallProgram()
    {
        if (_programUpdate is not { } update || IsRunning) return;
        var error = ProgramUpdater.Launch(update);
        if (error.Length > 0)
        {
            AddLog("warn", Strings.Format("Program.UpdateFailed", update.Version, error));
            return;
        }
        Save();
        System.Windows.Application.Current.Shutdown();
    }

    [RelayCommand]
    private async Task OpenUpdate()
    {
        if (_programUpdate is not { } update)
        {
            if (_updateUrl.Length == 0) return;
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(_updateUrl) { UseShellExecute = true });
            return;
        }
        if (_programBusy) return;
        if (IsRunning)
        {
            AddLog("info", Strings.Get("Program.UpdateAfterRun"));
            return;
        }
        if (!Views.ConfirmDialog.Ask(Strings.Get("Program.UpdateTitle"), Strings.Format("Program.UpdateQuestion", update.Version),
                                     Strings.Get("Program.UpdateYes"), Strings.Get("Account.DeleteCancel"))) return;
        if (!ProgramUpdater.Downloaded && !await DownloadProgramAsync()) return;
        InstallProgram();
    }

    private void CreateCore()
    {
        _core?.Dispose();
        _core = null;
        _connected = false;
        try
        {
            _core = new CoreClient(DataRoot, _settings.Language, OcrEnabled);
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or InvalidOperationException
                                      or BadImageFormatException)
        {
            CoreAvailable = false;
            ShowStatus("Status.CoreMissing");
            AddLog("error", e.Message);
            ShowTasks(Array.Empty<CoreTask>());
            return;
        }
        CoreAvailable = true;
        CoreVersion = _core.Version;
        _core.EventReceived += e => _dispatcher.BeginInvoke(() => OnCoreEvent(e));
        var error = _core.LastError;
        if (!string.IsNullOrEmpty(error))
        {
            ShowStatus("Status.DataError");
            AddLog("error", error);
        }
        ShowTasks(_core.GetTasks());
        if (string.IsNullOrEmpty(error)) ShowStatus("Status.Ready");
    }

    private void ShowStatus(string key)
    {
        StatusText = Strings.Get(key);
        StatusNote = Strings.Note(key);
    }

    // The tasks Core reported, in the data's order.
    internal void ShowTasks(IReadOnlyList<CoreTask> tasks)
    {
        _coreTasks = tasks;
        LoadTasks();
    }

    // The task list of the active profile: the fixed steps and, between them, the profile's order.
    private void LoadTasks()
    {
        _loadingTasks = true;
        var shown = SelectedTask?.Id;
        FirstTasks.Clear();
        MiddleTasks.Clear();
        LastTasks.Clear();
        var profile = SelectedProfile;
        // A profile that never had a task list starts with the fixed steps on. Once: after that the
        // switches are the player's, and a profile read from the settings keeps what it holds.
        if (ReferenceEquals(profile, _startingProfile) && _coreTasks.Count > 0)
        {
            _startingProfile = null;
            profile.SelectedTasks = RunOrder.PinnedIds(_coreTasks).ToList();
        }
        var parts = RunOrder.Build(_coreTasks, profile.Order);
        foreach (var (rows, tasks) in new[] { (FirstTasks, parts.First), (MiddleTasks, parts.Middle), (LastTasks, parts.Last) })
        {
            foreach (var t in tasks)
            {
                var row = new TaskItemViewModel(t, profile.SelectedTasks.Contains(t.Id),
                                                profile.TaskSettings.GetValueOrDefault(t.Id), OnTaskSettingsChanged);
                row.PropertyChanged += OnTaskRowChanged;
                row.ShowLastResult(_settings.LastResults.GetValueOrDefault(t.Id));
                rows.Add(row);
            }
        }
        UpdateRail();
        SelectedTask = AllTasks.FirstOrDefault(t => t.Id == shown);
        _loadingTasks = false;
        StartCommand.NotifyCanExecuteChanged();
    }

    // The rail follows the place in the list, not the task: it is set again after every change of order.
    private void UpdateRail()
    {
        var rows = AllTasks.ToList();
        for (var i = 0; i < rows.Count; ++i)
        {
            var row = rows[i];
            var last = i == rows.Count - 1;
            row.RailFade = rows.Count > 1 ? 1.0 - (double)i / (rows.Count - 1) : 1.0;
            row.RailAbove = i > 0;
            row.RailBelow = !last;
            row.RailNode = i == 0 && row.Pin == "first" ? "start" : last && row.Pin == "last" ? "end" : "step";
        }
    }

    private void AddProfileItem(TaskProfile profile)
    {
        Profiles.Add(profile);
        profile.PropertyChanged += (_, _) =>
        {
            if (_initializing) return;
            Save();
            OnPropertyChanged(nameof(WindowTitle));
        };
        OnPropertyChanged(nameof(WindowTitle));
    }

    partial void OnSelectedProfileChanged(TaskProfile value)
    {
        OnPropertyChanged(nameof(WindowTitle));
        if (_initializing) return;
        _settings.ActiveProfile = Profiles.IndexOf(value);
        Save();
        LoadTasks();
    }

    [RelayCommand]
    private void AddProfile()
    {
        if (IsRunning) return;
        var copy = SelectedProfile.Copy(Strings.Format("Profile.NewName", Profiles.Count + 1));
        _settings.Profiles.Add(copy);
        AddProfileItem(copy);
        SelectedProfile = copy;
    }

    [RelayCommand]
    private void DeleteProfile()
    {
        if (IsRunning || Profiles.Count <= 1) return;
        var profile = SelectedProfile;
        if (!Views.ConfirmDialog.Ask(Strings.Get("Profile.Delete"), Strings.Format("Profile.DeleteQuestion", profile.Name),
                                     Strings.Get("Account.DeleteConfirm"), Strings.Get("Account.DeleteCancel"))) return;
        _settings.Profiles.Remove(profile);
        Profiles.Remove(profile);
        SelectedProfile = Profiles[0];
        OnPropertyChanged(nameof(WindowTitle));
    }

    [RelayCommand]
    private void ResetOrder()
    {
        if (IsRunning) return;
        SelectedProfile.Order.Clear();
        Save();
        LoadTasks();
    }

    // Drag and drop in the middle list: the task takes the place of the one it was dropped on.
    // `to` is a place in that list; a fixed step is in no place of it and does not move.
    public void MoveTaskTo(TaskItemViewModel task, int to)
    {
        var from = MiddleTasks.IndexOf(task);
        if (IsRunning || from < 0 || to < 0 || to >= MiddleTasks.Count || from == to) return;
        MiddleTasks.Move(from, to);
        SelectedProfile.Order = MiddleTasks.Select(t => t.Id).ToList();
        UpdateRail();
        Save();
    }

    private void OnTaskSettingsChanged()
    {
        if (_initializing || _loadingTasks) return;
        SelectedProfile.TaskSettings = AllTasks.Where(t => t.HasSettings).ToDictionary(
            t => t.Id, t => t.SettingsJson().ToDictionary(kv => kv.Key, kv => kv.Value?.DeepClone()));
        Save();
    }

    private void OnTaskRowChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_loadingTasks || sender is not TaskItemViewModel row) return;
        switch (e.PropertyName)
        {
            case nameof(TaskItemViewModel.IsSelected):
                SelectedProfile.SelectedTasks = AllTasks.Where(t => t.IsSelected).Select(t => t.Id).ToList();
                Save();
                StartCommand.NotifyCanExecuteChanged();
                break;
            case nameof(TaskItemViewModel.IsShown):
                if (row.IsShown) SelectedTask = row;
                else if (ReferenceEquals(SelectedTask, row)) SelectedTask = null;
                break;
        }
    }

    private void OnSettingChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_initializing) return;
        switch (e.PropertyName)
        {
            case nameof(Controller):
                OnPropertyChanged(nameof(IsAdb));
                OnPropertyChanged(nameof(IsSteam));
                OnPropertyChanged(nameof(WindowTitle));
                break;
            case nameof(AdbSerial):
                OnPropertyChanged(nameof(WindowTitle));
                break;
            case nameof(ResetHourUtc):
            case nameof(ResetMinuteUtc):
                OnPropertyChanged(nameof(ResetLocalText));
                Calendar.ResetNote = ResetNote();
                Calendar.Reload();      // today may be another game day now
                break;
            case nameof(ScheduleMode):
                OnPropertyChanged(nameof(IsClockSchedule));
                OnPropertyChanged(nameof(IsResetSchedule));
                break;
            case nameof(IsRunning):
            case nameof(StatusText):
            case nameof(StatusNote):
            case nameof(NextRunText):
            case nameof(CoreVersion):
            case nameof(ResourceText):
            case nameof(ResourceVersion):
            case nameof(ResourceUpdatesSupported):
            case nameof(ProgramUpdatesSupported):
            case nameof(CoreAvailable):
            case nameof(IsAdb):
            case nameof(IsSteam):
            case nameof(ResetLocalText):
            case nameof(IsClockSchedule):
            case nameof(IsResetSchedule):
            case nameof(ScheduleWarning):
            case nameof(WindowTitle):
            case nameof(IsDarkTheme):
            case nameof(SelectedTab):
                return;
        }
        _settings.Controller = Controller;
        _settings.Capture = Capture;
        _settings.FitWindow = FitWindow;
        _settings.AdbPath = AdbPath;
        _settings.AdbSerial = AdbSerial;
        _settings.AdbScreencap = AdbScreencap;
        _settings.AdbTouch = AdbTouch;
        _settings.MaaTouchPath = MaaTouchPath;
        _settings.BackKeycode = BackKeycode;
        _settings.StartEmulator = StartEmulator;
        _settings.EmulatorPath = EmulatorPath;
        _settings.EmulatorArgs = EmulatorArgs;
        _settings.StartGame = StartGame;
        _settings.CloseGameAfter = CloseGameAfter;
        _settings.CloseEmulatorAfter = CloseEmulatorAfter;
        _settings.SteamStartGame = SteamStartGame;
        _settings.SteamCloseGame = SteamCloseGame;
        _settings.GameStartWaitSeconds = Math.Clamp(GameStartWaitSeconds, MinStartWait, MaxStartWait);
        _settings.EmulatorBootWaitSeconds = Math.Clamp(EmulatorBootWaitSeconds, MinStartWait, MaxStartWait);
        _settings.StopHotkey = StopHotkey;
        _settings.RetryFailed = RetryFailed;
        _settings.NotifyOnFinish = NotifyOnFinish;
        _settings.AfterRun = AfterRun;
        _settings.OcrEnabled = OcrEnabled;
        _settings.CheckUpdates = CheckUpdates;
        _settings.AutoUpdateResources = AutoUpdateResources;
        _settings.ProgramUpdate = ProgramUpdateMode;
        _settings.ScheduleEnabled = ScheduleEnabled;
        _settings.ResetHourUtc = Math.Clamp(ResetHourUtc, 0, 23);
        _settings.ResetMinuteUtc = Math.Clamp(ResetMinuteUtc, 0, 59);
        _settings.DelayMinutes = Math.Clamp(DelayMinutes, 0, 600);
        _settings.ScheduleMode = ScheduleMode;
        _settings.ScheduleHour = Math.Clamp(ScheduleHour, 0, 23);
        _settings.ScheduleMinute = Math.Clamp(ScheduleMinute, 0, 59);
        _settings.DataRoot = DataRoot;
        _settings.UiLanguage = UiLanguage;
        _settings.Theme = Theme;
        _settings.Language = GameLanguage;
        Save();
        _connected = false;  // connection settings may have changed: reconnect on the next start
        if (e.PropertyName is nameof(OcrEnabled) or nameof(DataRoot) or nameof(GameLanguage) && !IsRunning) CreateCore();
        UpdateNextRun();
    }

    private void Save()
    {
        try
        {
            _store.Save(_settings);
        }
        catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException)
        {
            AddLog("warn", Strings.Get("Log.SaveFailed") + " " + e.Message);
        }
    }

    private JsonObject ConnectArgs() => Controller == "adb"
        ? new JsonObject
        {
            ["type"] = "adb",
            ["adb_path"] = AdbPath,
            ["serial"] = AdbSerial,
            ["screencap"] = AdbScreencap,
            ["touch"] = AdbTouch,
            ["maatouch_path"] = MaaTouchPath,
            ["back_keycode"] = BackKeycode,
        }
        : new JsonObject { ["type"] = "steam", ["capture"] = Capture, ["fit_window"] = FitWindow };

    // Emulator runs with start/stop options: Core starts the emulator and the game and connects on
    // its worker (this can take minutes), so the UI thread does not connect itself.
    private JsonObject? PrepareArgs()
    {
        if (Controller == "steam")
        {
            if (!(SteamStartGame || SteamCloseGame)) return null;
            return new JsonObject
            {
                ["connect"] = ConnectArgs(),
                ["launch"] = new JsonObject
                {
                    ["start_game"] = SteamStartGame,
                    ["game_timeout_s"] = Math.Clamp(GameStartWaitSeconds, MinStartWait, MaxStartWait),
                },
                ["finish"] = new JsonObject { ["close_game"] = SteamCloseGame },
            };
        }
        if (Controller != "adb" || !(StartEmulator || StartGame || CloseGameAfter || CloseEmulatorAfter)) return null;
        return new JsonObject
        {
            ["connect"] = ConnectArgs(),
            ["launch"] = new JsonObject
            {
                ["emulator_path"] = StartEmulator ? EmulatorPath.Trim().Trim('"') : "",
                ["emulator_args"] = StartEmulator ? EmulatorArgs : "",
                ["start_game"] = StartGame,
                ["boot_timeout_s"] = Math.Clamp(EmulatorBootWaitSeconds, MinStartWait, MaxStartWait),
                ["game_timeout_s"] = Math.Clamp(GameStartWaitSeconds, MinStartWait, MaxStartWait),
            },
            ["finish"] = new JsonObject
            {
                ["close_game"] = CloseGameAfter,
                ["close_emulator"] = CloseEmulatorAfter,
            },
        };
    }

    private bool EnsureConnected()
    {
        if (_core is null) return false;
        var args = ConnectArgs();
        var key = args.ToJsonString();
        if (_connected && key == _connectedWith) return true;
        ShowStatus("Status.Connecting");
        if (!_core.Connect(args))
        {
            ShowStatus("Status.ConnectFailed");
            AddLog("error", _core.LastError);
            _connected = false;
            return false;
        }
        _connected = true;
        _connectedWith = key;
        return true;
    }

    private bool CanStart() => CoreAvailable && !IsRunning && AllTasks.Any(t => t.IsSelected);

    [RelayCommand(CanExecute = nameof(CanStart))]
    private void Start() => StartRun(scheduled: false);

    private void StartRun(bool scheduled)
    {
        if (_core is null || IsRunning) return;
        var selected = AllTasks.Where(t => t.IsSelected).Select(t => t.Id).ToList();
        if (selected.Count == 0) return;
        var prepare = PrepareArgs();
        if (prepare is null && !EnsureConnected()) return;
        if (prepare is not null) _connected = false;  // Core replaces its controller on the worker
        foreach (var t in AllTasks) t.SetStatus(t.IsSelected ? "pending" : "", "");
        var settings = new JsonObject();
        foreach (var t in AllTasks.Where(t => t.IsSelected && t.HasSettings)) settings[t.Id] = t.SettingsJson();
        if (!_core.Start(selected, settings, prepare, RetryFailed))
        {
            ShowStatus("Status.StartFailed");
            AddLog("error", _core.LastError);
            return;
        }
        _runIsScheduled = scheduled;
        BeginRunRecord(scheduled, DateTimeOffset.UtcNow);
        IsRunning = true;
        ShowStatus(scheduled ? "Status.RunningScheduled" : "Status.Running");
        // Core events reach this thread through the dispatcher, after this method: none is missed.
        OpenRunLog(selected);
    }

    // Core accepted the start: from here on the run gets a record, however it ends. Which tasks
    // read the resources and which spend AP comes from the task list.
    internal void BeginRunRecord(bool scheduled, DateTimeOffset start)
    {
        var day = GameDay.Of(start, Math.Clamp(ResetHourUtc, 0, 23), Math.Clamp(ResetMinuteUtc, 0, 59), TimeZoneInfo.Local);
        _recorder = new RunRecorder(start, scheduled, day,
                                    FirstTasks.Select(t => t.Id).ToList(), LastTasks.Select(t => t.Id).ToList(),
                                    _coreTasks.Where(t => t.SpendsAp).Select(t => t.Id).ToList());
    }

    // Each run's log is also written to <data>/logs/run_<time>.log (the newest MaxRunLogs are kept),
    // next to the failure screens in <data>/captures/, so a failure can be explained after the run.
    private const int MaxRunLogs = 30;
    private const int MaxRunLogLines = 100_000;
    private System.IO.StreamWriter? _runLog;
    private int _runLogLines;

    private void OpenRunLog(IReadOnlyList<string> tasks)
    {
        CloseRunLog();
        try
        {
            var dir = System.IO.Path.Combine(DataRoot, "logs");
            System.IO.Directory.CreateDirectory(dir);
            var path = System.IO.Path.Combine(dir, $"run_{DateTime.Now:yyyyMMdd_HHmmss}.log");
            _runLog = new System.IO.StreamWriter(path, append: true, new System.Text.UTF8Encoding(false)) { AutoFlush = true };
            _runLogLines = 0;
            _runLog.WriteLine($"MABA {AppVersion}, core {CoreVersion}, resources {ResourceVersion}, " +
                              $"retry {RetryFailed}, tasks: {string.Join(", ", tasks)}");
            foreach (var old in new System.IO.DirectoryInfo(dir).GetFiles("run_*.log")
                         .OrderByDescending(f => f.Name).Skip(MaxRunLogs))
                old.Delete();
            AddLog("info", Strings.Format("Log.RunLog", path));
        }
        catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException)
        {
            CloseRunLog();
            AddLog("warn", Strings.Format("Log.RunLogFailed", e.Message));
        }
    }

    private void CloseRunLog()
    {
        _runLog?.Dispose();
        _runLog = null;
    }

    [RelayCommand(CanExecute = nameof(IsRunning))]
    private void Stop()
    {
        if (_core?.Stop() == true) ShowStatus("Status.Stopping");
    }

    private bool CanRefreshDevices() => CoreAvailable && !IsRunning;

    [RelayCommand(CanExecute = nameof(CanRefreshDevices))]
    private void RefreshDevices()
    {
        if (_core is null) return;
        AdbDevices.Clear();
        foreach (var d in _core.ListAdbDevices(AdbPath))
            AdbDevices.Add(d.State == "device" ? d.Serial : $"{d.Serial} ({d.State})");
        if (AdbDevices.Count == 0)
            AddLog("warn", string.IsNullOrEmpty(_core.LastError) ? Strings.Get("Log.NoDevices") : _core.LastError);
    }

    [RelayCommand]
    private void ReloadData()
    {
        if (IsRunning) return;
        CreateCore();
    }

    [RelayCommand]
    private void ClearLog() => Log.Clear();

    private static string AccountsFolder =>
        System.IO.Path.Combine(System.IO.Path.GetDirectoryName(SettingsStore.FilePath)!, "accounts");

    // One box per accounts/<uid>.json: a new UID seen by the account record gets its own file.
    private void LoadAccounts()
    {
        Accounts.Clear();
        foreach (var card in AccountCard.LoadAll(AccountsFolder)) Accounts.Add(card);
        OnPropertyChanged(nameof(HasAccounts));
        Calendar.Reload();      // the names of the accounts, and what a deleted account took along
    }

    private void ShowLastRun(RunRecord? run) => LastRun = LastRunTile.From(run, Strings.Find, TimeZoneInfo.Local);

    // The history lives in the same file, so this cannot be undone; the next account record starts over.
    [RelayCommand]
    private void DeleteAccount(AccountCard card)
    {
        var question = string.Format(Strings.Get("Account.DeleteQuestion"), card.Nickname, card.Uid);
        if (!Views.ConfirmDialog.Ask(Strings.Get("Account.Delete"), question,
                                     Strings.Get("Account.DeleteConfirm"), Strings.Get("Account.DeleteCancel"))) return;
        RemoveAccount(card);
    }

    // The account's record file and the run records of that UID go together.
    internal void RemoveAccount(AccountCard card)
    {
        try
        {
            System.IO.File.Delete(System.IO.Path.Combine(AccountsFolder, card.Uid + ".json"));
            if (long.TryParse(card.Uid, out var uid) && _runs.DeleteAccount(uid) > 0) ShowLastRun(_runs.Load().LastOrDefault());
        }
        catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException)
        {
            StatusText = e.Message;
            StatusNote = "";
        }
        LoadAccounts();
    }

    internal void OnCoreEvent(JsonObject e)
    {
        switch (e["type"]?.GetValue<string>())
        {
            case "log":
                AddLog(e["level"]?.GetValue<string>() ?? "info", e["message"]?.GetValue<string>() ?? "");
                break;
            case "task":
            {
                var id = e["id"]?.GetValue<string>();
                var task = AllTasks.FirstOrDefault(t => t.Id == id);
                var status = e["status"]?.GetValue<string>() ?? "";
                var message = e["message"]?.GetValue<string>() ?? "";
                task?.SetStatus(status, message);
                if (id is not null) _recorder?.OnTask(id, status, message, e["values"] as JsonObject);
                if (id is not null && status is "succeeded" or "failed" or "skipped" or "cancelled")
                {
                    var result = new TaskResult(DateTimeOffset.UtcNow, status, message);
                    _settings.LastResults[id] = result;
                    task?.ShowLastResult(result);
                }
                break;
            }
            case "failure_frame":
                AddLog("warn", Strings.Format("Log.FailureFrame", e["path"]?.GetValue<string>() ?? ""));
                break;
            case "run" when e["status"]?.GetValue<string>() == "finished":
            {
                IsRunning = false;
                LoadAccounts();
                var ok = e["ok"]?.GetValue<bool>() ?? false;
                var cancelled = e["cancelled"]?.GetValue<bool>() ?? false;
                var error = e["error"]?.GetValue<string>() ?? "";
                if (!string.IsNullOrEmpty(error)) AddLog("error", error);
                ShowStatus(cancelled ? "Status.Cancelled" : ok ? "Status.Finished" : "Status.FinishedWithErrors");
                // The record of this run: also for a stopped run and one that ended with an error.
                var record = _recorder?.Finish(DateTimeOffset.UtcNow, cancelled, error);
                _recorder = null;
                var changes = "";
                if (record is not null)
                {
                    try
                    {
                        _runs.Append(record);
                    }
                    catch (Exception x) when (x is System.IO.IOException or UnauthorizedAccessException)
                    {
                        AddLog("warn", Strings.Format("Log.RunRecordFailed", x.Message));
                    }
                    ShowLastRun(record);
                    Calendar.Reload();
                    changes = ChangesText(record);
                    if (changes.Length > 0) AddLog("info", changes);
                }
                CloseRunLog();
                Save();
                if (NotifyOnFinish && !cancelled)
                {
                    int Count(string result) => record?.Tasks.Count(t => t.Status == result) ?? 0;
                    var counts = Strings.Format("Notice.Counts", Count("succeeded"), Count("failed"), Count("skipped"));
                    // Showing it is up to the tray, which can refuse. The end of the run goes on either way.
                    try
                    {
                        RunNotice?.Invoke(StatusText, changes.Length > 0 ? counts + "\n" + changes : counts, !ok);
                    }
                    catch (Exception x)
                    {
                        AddLog("warn", Strings.Format("Log.NoticeFailed", x.Message));
                    }
                }
                if (_runIsScheduled)
                {
                    // A scheduled day counts as done even after failures: retrying in a loop
                    // would hammer the game. The log says what failed.
                    _settings.LastScheduledRun = DateTimeOffset.UtcNow;
                    Save();
                }
                UpdateNextRun();
                // After the handler: the question below runs its own message loop.
                if (!cancelled && AfterRun != "none") _dispatcher.BeginInvoke(RunAfterAction);
                break;
            }
        }
    }

    // What the player chose to happen after a run. Never after a run stopped by hand.
    private void RunAfterAction()
    {
        if (IsRunning) return;
        switch (AfterRun)
        {
            case "exit":
                Save();
                System.Windows.Application.Current.Shutdown();
                break;
            case "shutdown":
                // Windows counts down by itself, so the PC turns off even when nobody answers.
                if (!PowerControl.ScheduleShutdown())
                {
                    AddLog("warn", Strings.Get("AfterRun.ShutdownFailed"));
                    break;
                }
                AddLog("info", Strings.Format("AfterRun.ShutdownLog", PowerControl.ShutdownDelaySeconds));
                Save();
                var keep = Views.ConfirmDialog.Ask(
                    Strings.Get("AfterRun.shutdown"),
                    Strings.Format("AfterRun.ShutdownQuestion", PowerControl.ShutdownDelaySeconds),
                    Strings.Get("AfterRun.ShutdownKeep"), Strings.Get("AfterRun.ShutdownCancel"));
                if (!keep)
                    AddLog("info", Strings.Get(PowerControl.CancelShutdown() ? "AfterRun.ShutdownCancelled" : "AfterRun.ShutdownFailed"));
                break;
        }
    }

    // What the run changed, for the log and the notification; "" when it read nothing to tell.
    private static string ChangesText(RunRecord run)
    {
        var ap = RunFigures.ApUsedOf(run);
        if (RunFigures.Change(run, "credits") is null && RunFigures.Change(run, "pyroxene") is null && ap.Total is null) return "";
        var used = LastRunTile.ApNumber(run, Strings.Find);
        if (ap.Partial && ap.Total is not null) used = Strings.Format("Tile.Partial", used);
        return Strings.Format("Summary.ChangesFormat", LastRunTile.Change(run, "credits", Strings.Find),
                              LastRunTile.Change(run, "pyroxene", Strings.Find), used);
    }

    // The stop key, pressed in any window while a run is going.
    public void StopByHotkey()
    {
        if (!IsRunning) return;
        AddLog("info", Strings.Get("Log.StoppedByHotkey"));
        Stop();
    }

    // The stop key could not be taken (another program holds it).
    public void NoteStopHotkeyUnavailable() => AddLog("warn", Strings.Get("Log.StopHotkeyUnavailable"));

    private void AddLog(string level, string message)
    {
        if (string.IsNullOrEmpty(message)) return;
        var entry = new LogEntry(DateTime.Now, level, message);
        Log.Add(entry);
        while (Log.Count > MaxLogEntries) Log.RemoveAt(0);
        if (_runLog is null || _runLogLines++ >= MaxRunLogLines) return;
        try
        {
            _runLog.WriteLine($"{entry.Time:HH:mm:ss} [{level}] {message}");
        }
        catch (System.IO.IOException)
        {
            CloseRunLog();  // a full or lost disk: the run goes on without its file
        }
    }

    private ScheduleInfo? QuerySchedule() =>
        CoreClient.NextRun(DateTimeOffset.UtcNow, _settings.LastScheduledRun, ResetHourUtc, ResetMinuteUtc,
                           DelayMinutes, ScheduleMode, ScheduleHour, ScheduleMinute);

    // A run started shortly before the server reset may still be going when the game day changes.
    private const int NearResetMinutes = 60;

    private void UpdateNextRun()
    {
        if (!ScheduleEnabled || !CoreAvailable)
        {
            NextRunText = Strings.Get("Schedule.Off");
            ScheduleWarning = "";
            return;
        }
        var info = QuerySchedule();
        NextRunText = info is null
            ? Strings.Get("Schedule.Invalid")
            : Strings.Format("Schedule.Next", info.Next.ToLocalTime().ToString("yyyy-MM-dd HH:mm"));
        ScheduleWarning = info?.MinutesBeforeReset is int m && m < NearResetMinutes
            ? Strings.Format("Schedule.NearReset", m)
            : "";
    }

    private bool _scheduledStarting;

    // A scheduled run first takes newer resources, so a fix for a changed game screen is in use
    // the same day even when the program has been open for a long time.
    private async void CheckSchedule()
    {
        UpdateNextRun();
        if (!ScheduleEnabled || !CoreAvailable || IsRunning || _scheduledStarting) return;
        var info = QuerySchedule();
        if (info?.Due != true) return;
        _scheduledStarting = true;
        try
        {
            if (CheckUpdates) await CheckResourcesAsync(manual: false);
        }
        finally
        {
            _scheduledStarting = false;
        }
        if (!ScheduleEnabled || !CoreAvailable || IsRunning) return;
        AddLog("info", Strings.Get("Log.ScheduledStart"));
        StartRun(scheduled: true);
        if (!IsRunning)
        {
            // Could not start (not connected, nothing selected): do not retry every 30 s today.
            _settings.LastScheduledRun = DateTimeOffset.UtcNow;
            Save();
            UpdateNextRun();
        }
    }

    public void Dispose()
    {
        _scheduleTimer.Stop();
        // The program is closed while a run is going: what the run did so far is kept as a stopped run.
        if (_recorder is { } recorder)
        {
            _recorder = null;
            try
            {
                _runs.Append(recorder.Finish(DateTimeOffset.UtcNow, cancelled: true, ""));
            }
            catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException)
            {
                // The window is going: there is no log left to say so.
            }
        }
        _core?.Dispose();
        _core = null;
    }
}
