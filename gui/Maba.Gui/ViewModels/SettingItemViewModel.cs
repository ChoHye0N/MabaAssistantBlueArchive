// SPDX-License-Identifier: AGPL-3.0-only
// SPDX-FileCopyrightText: 2026 MabaAssistantBlueArchive contributors
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using CommunityToolkit.Mvvm.ComponentModel;
using Maba.Gui.Native;

namespace Maba.Gui.ViewModels;

// How a setting is drawn. It follows from the setting's type and the hints in the task data
// (`ui`, `zero_is`): no task and no key is named here.
public enum SettingControl
{
    Switch,          // bool
    BoolSegments,    // bool, `ui: segmented`: two segments with their own texts
    GroupSwitch,     // bool, `ui: group_switch`: the switch in the header of its block
    Number,          // int
    IntSegments,     // int, `ui: segmented`: one segment per value
    MaxSegments,     // int from 0 with `zero_is: max` and few values: "max", then one segment per value
    MaxOrNumber,     // the same with many values: "max" or a typed number
    DropDown,        // choice
    ChoiceSegments,  // choice, `ui: segmented`
    ListSegments,    // list of choices, `ui: segmented`: any number of segments is on
    Checklist,       // list of choices, `ui: checklist`: named toggle buttons
    ListText,        // list: free text
}

// One segment of a bar, or one button of a check list.
public partial class SegmentItem : ObservableObject
{
    private readonly Action<SegmentItem> _pressed;

    public SegmentItem(string value, string label, Action<SegmentItem> pressed)
    {
        Value = value;
        Label = label;
        _pressed = pressed;
    }

    public string Value { get; }
    public string Label { get; }

    [ObservableProperty] private bool _isOn;

    partial void OnIsOnChanged(bool value) => _pressed(this);
}

// One task setting as declared in tasks/<id>.json. Core validates the values again on start.
public partial class SettingItemViewModel : ObservableObject
{
    // With `zero_is`: up to this many values besides 0 get a segment each; more get a number field.
    private const int MostValueSegments = 4;
    private const string MaxSegment = "max", CustomSegment = "custom";

    private readonly CoreSetting _setting;
    private readonly Action _changed;
    private readonly Func<string, string?> _text;
    private bool _loading;   // a saved value is being shown: not a change
    private bool _syncing;   // the segments are being set from the value: not a press

    // `text`: a GUI string by its key, null when there is none.
    public SettingItemViewModel(string taskId, CoreSetting setting, JsonNode? saved, Action changed, Func<string, string?> text)
    {
        _setting = setting;
        _changed = changed;
        _text = text;
        Key = setting.Key;
        var label = $"Setting.{taskId}.{setting.Key}";
        Label = text(label) ?? setting.Description;
        Hint = text($"SettingHint.{taskId}.{setting.Key}") ?? "";
        Group = setting.Group;
        Choices = setting.Choices;
        ChoiceItems = setting.Choices.Select(c => new Choice(c, ChoiceLabel(c))).ToArray();
        Min = setting.Min ?? 0;
        Max = setting.Max ?? 0;
        Control = ControlOf(setting);
        Segments = Control switch
        {
            SettingControl.BoolSegments => new[] { Segment("false", Get(label + ".off")), Segment("true", Get(label + ".on")) },
            SettingControl.IntSegments => Enumerable.Range(Min, Max - Min + 1).Select(n => Segment(Whole(n), text($"{label}.{n}") ?? ValueLabel(n))).ToArray(),
            SettingControl.MaxSegments => Enumerable.Range(0, Max + 1).Select(n => Segment(Whole(n), n == 0 ? Get("Setting.Max") : Times(n))).ToArray(),
            SettingControl.MaxOrNumber => new[] { Segment(MaxSegment, Get("Setting.Max")), Segment(CustomSegment, Get("Setting.Custom")) },
            SettingControl.ChoiceSegments => setting.Choices.Select(c => Segment(c, ChoiceLabel(c))).ToArray(),
            SettingControl.ListSegments => setting.Choices.Select(c => Segment(c, c)).ToArray(),
            SettingControl.Checklist => setting.Choices.Select(c => Segment(c, setting.Labels.TryGetValue(c, out var l) ? l : c)).ToArray(),
            _ => Array.Empty<SegmentItem>(),
        };
        _loading = true;
        if (!Show(saved)) Show(setting.Default);  // a saved value the declaration no longer allows
        SyncSegments();
        _loading = false;
    }

    private static SettingControl ControlOf(CoreSetting s) => s.Type switch
    {
        "bool" => s.Ui switch
        {
            "segmented" => SettingControl.BoolSegments,
            "group_switch" => SettingControl.GroupSwitch,
            _ => SettingControl.Switch,
        },
        "int" when s.ZeroIs == "max" => (s.Max ?? 0) <= MostValueSegments ? SettingControl.MaxSegments : SettingControl.MaxOrNumber,
        "int" => s.Ui == "segmented" ? SettingControl.IntSegments : SettingControl.Number,
        "choice" => s.Ui == "segmented" ? SettingControl.ChoiceSegments : SettingControl.DropDown,
        _ => s.Ui switch
        {
            "segmented" => SettingControl.ListSegments,
            "checklist" => SettingControl.Checklist,
            _ => SettingControl.ListText,
        },
    };

    public string Key { get; }
    public string Label { get; }
    // Small text beside the label, or "".
    public string Hint { get; }
    // The block the setting stands in, "" for a plain row.
    public string Group { get; }
    public SettingControl Control { get; }
    public IReadOnlyList<string> Choices { get; }
    // The choices with their names in the display language ("highest" reads as a word, a number stays).
    public IReadOnlyList<Choice> ChoiceItems { get; }
    // The segments of a bar or the buttons of a check list; empty for the other controls.
    public IReadOnlyList<SegmentItem> Segments { get; }
    public int Min { get; }
    public int Max { get; }
    public bool IsBool => _setting.Type == "bool";
    public bool IsInt => _setting.Type == "int";
    public bool IsChoice => _setting.Type == "choice";
    public bool IsChecklist => Control == SettingControl.Checklist;
    public bool IsList => _setting.Type == "list" && !IsChecklist;
    // Allowed items, or an example when any text is allowed (student names).
    public string ListHint => Choices.Count == 0 ? Get("Setting.ListExample") : string.Join(", ", Choices);

    // A string that is missing shows as its key, as everywhere in the program.
    private string Get(string key) => _text(key) ?? key;

    private string ChoiceLabel(string value) => _text("Choice." + value) ?? value;

    // An int that starts at 0 counts something ("안 함", "1회", ...); one that starts later numbers things.
    private string ValueLabel(int n) => Min > 0 ? Whole(n) : n == 0 ? Get("Setting.None") : Times(n);

    private string Times(long n) => string.Format(Get("Setting.TimesFormat"), n);

    private static string Whole(double n) => ((long)Math.Round(n)).ToString(CultureInfo.InvariantCulture);

    private SegmentItem Segment(string value, string label) => new(value, label, Pressed);

    private bool IsMulti => Control is SettingControl.ListSegments or SettingControl.Checklist;

    [ObservableProperty] private bool _boolValue;
    [ObservableProperty] private double _intValue;
    [ObservableProperty] private string _choiceValue = "";
    [ObservableProperty] private string _listText = "";
    // MaxOrNumber: the typed number is in use (the value is 0 otherwise), and the number itself, which
    // is kept while "max" is chosen so it is there again when the player comes back to it.
    [ObservableProperty] private bool _isCustom;
    [ObservableProperty] private double _customValue = 1;

    partial void OnBoolValueChanged(bool value) => ValueChanged();
    partial void OnIntValueChanged(double value) => ValueChanged();
    partial void OnChoiceValueChanged(string value) => ValueChanged();
    partial void OnListTextChanged(string value) => ValueChanged();

    partial void OnIsCustomChanged(bool value)
    {
        if (Control != SettingControl.MaxOrNumber) return;
        IntValue = value ? CustomValue : 0;
        SyncSegments();
    }

    partial void OnCustomValueChanged(double value)
    {
        // 0 is "max" and never a typed number.
        var fit = Math.Clamp(Math.Round(value), 1, Math.Max(1, Max));
        if (fit != value)
        {
            CustomValue = fit;
            return;
        }
        if (IsCustom) IntValue = fit;
    }

    private void ValueChanged()
    {
        SyncSegments();
        OnPropertyChanged(nameof(DisplayValue));
        OnPropertyChanged(nameof(ValueKey));
        OnPropertyChanged(nameof(BelowMinItems));
        if (!_loading) _changed();
    }

    // A segment was switched, by the player or by a control that keeps one of a group checked.
    private void Pressed(SegmentItem segment)
    {
        if (_syncing) return;
        if (IsMulti)
        {
            ValueChanged();
            return;
        }
        if (segment.IsOn)
        {
            switch (Control)
            {
                case SettingControl.BoolSegments: BoolValue = segment.Value == "true"; break;
                case SettingControl.IntSegments or SettingControl.MaxSegments: IntValue = long.Parse(segment.Value, CultureInfo.InvariantCulture); break;
                case SettingControl.MaxOrNumber: IsCustom = segment.Value == CustomSegment; break;
                case SettingControl.ChoiceSegments: ChoiceValue = segment.Value; break;
            }
        }
        SyncSegments();  // also after a press on the chosen segment: it stays chosen
    }

    // Exactly the segment of the value is on.
    private void SyncSegments()
    {
        if (IsMulti || Segments.Count == 0) return;
        var chosen = Control switch
        {
            SettingControl.BoolSegments => BoolValue ? "true" : "false",
            SettingControl.IntSegments or SettingControl.MaxSegments => Whole(IntValue),
            SettingControl.MaxOrNumber => IsCustom ? CustomSegment : MaxSegment,
            _ => ChoiceValue,
        };
        _syncing = true;
        foreach (var s in Segments) s.IsOn = s.Value == chosen;
        _syncing = false;
    }

    // Shows a value when the declaration allows it: the right JSON kind, inside the range, one of the
    // choices. A list keeps the items that are still allowed.
    private bool Show(JsonNode? node)
    {
        if (node is null) return false;
        var value = JsonSerializer.SerializeToElement(node);  // one way to read it, whatever made the node
        switch (_setting.Type)
        {
            case "bool":
                if (value.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) return false;
                BoolValue = value.GetBoolean();
                return true;
            case "int":
                if (value.ValueKind != JsonValueKind.Number || !value.TryGetInt64(out var n) || n < Min || n > Max) return false;
                if (Control == SettingControl.MaxOrNumber && n > 0)
                {
                    CustomValue = n;
                    IsCustom = true;
                }
                IntValue = n;
                return true;
            case "choice":
                if (value.ValueKind != JsonValueKind.String || !Choices.Contains(value.GetString()!)) return false;
                ChoiceValue = value.GetString()!;
                return true;
            default:
                if (value.ValueKind != JsonValueKind.Array) return false;
                var items = value.EnumerateArray().Where(v => v.ValueKind == JsonValueKind.String).Select(v => v.GetString()!)
                                 .Where(s => Choices.Count == 0 || Choices.Contains(s)).Distinct().ToList();
                if (IsMulti)
                {
                    foreach (var s in Segments) s.IsOn = items.Contains(s.Value);
                }
                else
                {
                    ListText = string.Join(", ", items);
                }
                return true;
        }
    }

    private IReadOnlyList<string> ListItems() => IsMulti
        ? Segments.Where(s => s.IsOn).Select(s => s.Value).ToList()
        : ListText.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    // A list with fewer chosen items than the task data asks for (`min_items`).
    public bool BelowMinItems => _setting.Type == "list" && ListItems().Count < _setting.MinItems;

    // The value as the control shows it: "최대", "2회", the chosen segment's text, a list joined with
    // ", ". A switch shows no text.
    public string DisplayValue => Control switch
    {
        SettingControl.Switch or SettingControl.GroupSwitch => "",
        SettingControl.BoolSegments or SettingControl.IntSegments or SettingControl.MaxSegments or SettingControl.ChoiceSegments =>
            Segments.FirstOrDefault(s => s.IsOn)?.Label ?? "",
        SettingControl.Number => Whole(IntValue),
        SettingControl.MaxOrNumber => IsCustom ? Times((long)Math.Round(IntValue)) : Get("Setting.Max"),
        SettingControl.DropDown => ChoiceLabel(ChoiceValue),
        SettingControl.ListSegments or SettingControl.Checklist => string.Join(", ", Segments.Where(s => s.IsOn).Select(s => s.Label)),
        _ => string.Join(", ", ListItems()),
    };

    // The value as it stands in a string key: "true", "0", "highest"; "" for a list.
    public string ValueKey => _setting.Type switch
    {
        "bool" => BoolValue ? "true" : "false",
        "int" => Whole(IntValue),
        "choice" => ChoiceValue,
        _ => "",
    };

    // What stands for a bool that is on: the text of its "on" segment, its label for a plain switch.
    public string OnText => Control == SettingControl.BoolSegments ? Segments[1].Label : Label;

    public JsonNode? ToJson() => _setting.Type switch
    {
        "bool" => JsonValue.Create(BoolValue),
        "int" => JsonValue.Create((long)Math.Round(IntValue)),
        "choice" => JsonValue.Create(ChoiceValue),
        _ => new JsonArray(ListItems().Select(s => (JsonNode?)JsonValue.Create(s)).ToArray()),
    };
}
