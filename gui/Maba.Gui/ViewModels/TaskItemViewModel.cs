// SPDX-License-Identifier: AGPL-3.0-only
// SPDX-FileCopyrightText: 2026 MabaAssistantBlueArchive contributors
using System.Collections.ObjectModel;
using System.Text.Json.Nodes;
using CommunityToolkit.Mvvm.ComponentModel;
using Maba.Gui.Native;

namespace Maba.Gui.ViewModels;

public partial class TaskItemViewModel : ObservableObject
{
    private readonly Func<string, string?> _text;
    private readonly Action _settingsChanged;

    // `text`: a GUI string by its key, null when there is none; the program's string table without it.
    public TaskItemViewModel(CoreTask task, bool selected, IReadOnlyDictionary<string, JsonNode?>? saved,
                             Action settingsChanged, Func<string, string?>? text = null)
    {
        _text = text ?? Strings.Find;
        _settingsChanged = settingsChanged;
        foreach (var s in task.Settings)
            Settings.Add(new SettingItemViewModel(task.Id, s, saved is not null && saved.TryGetValue(s.Key, out var v) ? v : null,
                                                  OnSettingChanged, _text));
        PlainSettings = Settings.Where(s => s.Group.Length == 0).ToList();
        var number = 0;
        Groups = Settings.Where(s => s.Group.Length > 0).GroupBy(s => s.Group)
            .Select(g => new SettingGroupViewModel(task.Id, g.Key, task.GroupSequence ? ++number : 0, g.ToList(), _text))
            .ToList();
        HasSummary = task.GroupSequence;
        Id = task.Id;
        Pin = task.Pin;
        FixedCaption = Pin switch
        {
            "first" => Strings.Get("Tasks.PinFirst"),
            "last" => Strings.Get("Tasks.PinLast"),
            _ => "",
        };
        var localized = Strings.Get("Task." + task.Id);
        Name = localized == "Task." + task.Id ? task.Name : localized;
        Note = Strings.Note("Task." + task.Id);
        Implemented = task.Implemented;
        NeedsOcr = task.NeedsOcr;
        // Under the title, in the display language: the tasks this one waits for.
        Meta = task.After.Count == 0
            ? ""
            : Strings.Get("Tasks.After") + ": " + string.Join(", ", task.After.Select(DisplayName));
        _isSelected = selected;
        _statusText = Implemented ? "" : Strings.Get("Task.NotImplemented");
        Description = Optional("TaskInfo." + task.Id);
        DescriptionNote = Strings.Note("TaskInfo." + task.Id);
        Warning = Optional("TaskWarn." + task.Id);
        BuildSummary();
    }

    // A task's name in the display language; its id when the table has none.
    private static string DisplayName(string id) => Strings.Get("Task." + id) is var s && s != "Task." + id ? s : id;

    private static string Optional(string key) => Strings.Get(key) is var s && s != key ? s : "";

    public string Id { get; }
    // "first" or "last" for a step fixed to that end of every run, "" for a task of the middle list.
    public string Pin { get; }
    public bool IsFixed => Pin is "first" or "last";
    // Over the name of a fixed step: where it stands.
    public string FixedCaption { get; }
    public string Name { get; }
    public string Note { get; }                 // beside the name, smaller and paler
    public bool Implemented { get; }
    public bool NeedsOcr { get; }
    public string Meta { get; }
    // Every setting in the order of the file: what is saved and sent to Core.
    public ObservableCollection<SettingItemViewModel> Settings { get; } = new();
    public bool HasSettings => Settings.Count > 0;
    // As the screen draws them: the settings without a group as plain rows, then one block per group
    // in the order of each group's first setting.
    public IReadOnlyList<SettingItemViewModel> PlainSettings { get; }
    public IReadOnlyList<SettingGroupViewModel> Groups { get; }

    // The summary line of a task whose blocks run in sequence, rebuilt on every change of a setting.
    public bool HasSummary { get; }

    [ObservableProperty]
    private IReadOnlyList<SummaryStep> _summarySteps = Array.Empty<SummaryStep>();

    [ObservableProperty]
    private string _summaryText = "";

    private void BuildSummary()
    {
        if (!HasSummary) return;
        SummarySteps = TaskSummaryBuilder.Build(Id, Groups, _text);
        SummaryText = TaskSummaryBuilder.Text(SummarySteps, _text("Tasks.SummaryNone") ?? "Tasks.SummaryNone");
    }

    private void OnSettingChanged()
    {
        BuildSummary();
        _settingsChanged();
    }
    public string Description { get; }
    public string DescriptionNote { get; }
    public string Warning { get; }

    // Beside the name: what the last run did with the task, or that the task is off.
    public string ShortStatus => IsSelected ? _statusLabel : Strings.Get("Status.off");
    private string _statusLabel = "";

    // The task shown on the right. The three parts of the list are three lists on the screen, so
    // each row carries the mark itself.
    [ObservableProperty]
    private bool _isShown;

    // The rail of the run-order list, by the row's place in the whole list. The fade runs from 1 on
    // the first row to 0 on the last and only decorates; the node is "start" on a first fixed step
    // at the top, "end" on a last fixed step at the bottom and "step" on every other row.
    [ObservableProperty]
    private double _railFade = 1.0;

    [ObservableProperty]
    private string _railNode = "step";

    [ObservableProperty]
    private bool _railAbove;

    [ObservableProperty]
    private bool _railBelow;

    [ObservableProperty]
    private string _lastResult = "";

    public void ShowLastResult(Services.TaskResult? r)
    {
        LastResult = r is null ? "" : $"{r.Time.ToLocalTime():MM-dd HH:mm} · {Strings.Get("Status." + r.Status)}"
                                       + (string.IsNullOrEmpty(r.Message) ? "" : $": {r.Message}");
    }

    public JsonObject SettingsJson()
    {
        var o = new JsonObject();
        foreach (var s in Settings) o[s.Key] = s.ToJson();
        return o;
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShortStatus))]
    private bool _isSelected;

    [ObservableProperty]
    private string _status = "";

    [ObservableProperty]
    private string _statusText;

    public void SetStatus(string status, string message)
    {
        Status = status;
        var label = string.IsNullOrEmpty(status) ? "" : Strings.Get("Status." + status);
        _statusLabel = label;
        OnPropertyChanged(nameof(ShortStatus));
        if (label.Length == 0)
        {
            StatusText = Implemented ? "" : Strings.Get("Task.NotImplemented");
            return;
        }
        StatusText = string.IsNullOrEmpty(message) ? label : $"{label}: {message}";
    }
}
