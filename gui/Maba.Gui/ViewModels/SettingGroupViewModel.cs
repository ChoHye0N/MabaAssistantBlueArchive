// SPDX-License-Identifier: AGPL-3.0-only
// SPDX-FileCopyrightText: 2026 MabaAssistantBlueArchive contributors
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Maba.Gui.ViewModels;

// The settings of one `group` of a task, drawn as one block.
public sealed partial class SettingGroupViewModel : ObservableObject
{
    private readonly string _taskId;
    private readonly Func<string, string?> _text;

    // `settings`: the group's settings in the order of the file. `number`: 1, 2, ... when the task's
    // groups run in sequence, else 0.
    public SettingGroupViewModel(string taskId, string id, int number, IReadOnlyList<SettingItemViewModel> settings,
                                 Func<string, string?> text)
    {
        _taskId = taskId;
        _text = text;
        Id = id;
        Number = number;
        Title = text($"SettingGroup.{taskId}.{id}") ?? id;
        Switch = settings.FirstOrDefault(s => s.Control == SettingControl.GroupSwitch);
        Items = settings.Where(s => !ReferenceEquals(s, Switch)).ToList();
        foreach (var s in settings) s.PropertyChanged += OnSettingChanged;
    }

    public string Id { get; }
    public string Title { get; }
    public int Number { get; }
    // The switch in the block's header, when the group has one.
    public SettingItemViewModel? Switch { get; }
    // The rows of the block: its settings without the switch.
    public IReadOnlyList<SettingItemViewModel> Items { get; }
    // A group without a switch is always on.
    public bool IsOn => Switch?.BoolValue ?? true;

    // Under the rows while the group is on: the text of the first setting with too few items chosen.
    public string Warning =>
        IsOn && Items.FirstOrDefault(i => i.BelowMinItems) is { } item ? _text($"SettingWarn.{_taskId}.{item.Key}") ?? "" : "";

    private void OnSettingChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (ReferenceEquals(sender, Switch) && e.PropertyName == nameof(SettingItemViewModel.BoolValue))
        {
            OnPropertyChanged(nameof(IsOn));
            OnPropertyChanged(nameof(Warning));
        }
        else if (e.PropertyName == nameof(SettingItemViewModel.BelowMinItems))
        {
            OnPropertyChanged(nameof(Warning));
        }
    }
}
