// SPDX-License-Identifier: AGPL-3.0-only
// SPDX-FileCopyrightText: 2026 MabaAssistantBlueArchive contributors
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using Maba.Gui.Native;
using Maba.Gui.ViewModels;
using Maba.Gui.Views;
using NumberBox = Wpf.Ui.Controls.NumberBox;
using Path = System.Windows.Shapes.Path;

namespace Maba.Gui.Tests;

// The settings of a task as drawn: one control per kind, blocks, the summary line.
public static class SettingsViewTests
{
    private const double Wide = 733, Narrow = 513;   // the pane of a 1180 and of a 960 px window

    private static readonly Func<string, string?> Text = Make.Text(new Dictionary<string, string>(Make.MissionStrings())
    {
        ["Setting.t.mode"] = "여러 개일 때", ["Setting.t.mode.off"] = "모두 실행", ["Setting.t.mode.on"] = "하루에 하나씩",
        ["SettingHint.t.mode"] = "도움말",
    });

    private static readonly string[] Seven = { "1", "2", "3", "4", "5", "6", "7" };

    // One plain setting of every kind.
    private static CoreTask Kinds() => Make.Task("t", "",
        Make.Setting("on", "bool", true),
        Make.Setting("mode", "bool", ui: "segmented"),
        Make.Setting("count", "int", 2, 1, 9),
        Make.Setting("team", "int", 1, 1, 4, ui: "segmented"),
        Make.Setting("few", "int", 0, 0, 3, zeroIs: "max"),
        Make.Setting("many", "int", 0, 0, 50, zeroIs: "max"),
        Make.Setting("stage", "choice", choices: new[] { "highest", "05" }),
        Make.Setting("pick", "choice", choices: new[] { "highest", "05" }, ui: "segmented"),
        Make.Setting("presets", "list", choices: Seven, ui: "segmented"),
        Make.Setting("rooms", "list", choices: new[] { "a", "b", "c" }, ui: "checklist",
                     labels: new Dictionary<string, string> { ["a"] = "가", ["b"] = "나", ["c"] = "다" }),
        Make.Setting("names", "list"));

    private static TaskItemViewModel Vm(CoreTask task, string saved = "{}") => new(task, true, Make.Saved(saved), () => { }, Text);

    private static TaskSettingsView View(TaskItemViewModel task, double width = Wide)
    {
        Host.App();
        var view = new TaskSettingsView { DataContext = task };
        Look.Lay(view, width);
        return view;
    }

    private static string Name(DependencyObject element) => AutomationProperties.GetName(element);

    // The label of a plain setting without a string: the data's own text.
    private static string Label(string key) => key + " (description)";

    private static SettingItemViewModel Setting(TaskItemViewModel task, string key) => task.Settings.First(s => s.Key == key);

    private static string Json(TaskItemViewModel task, string key) => Setting(task, key).ToJson()!.ToJsonString();

    // The segments of one bar: its radio buttons, or its toggle buttons when any number can be on.
    private static List<T> Segments<T>(DependencyObject root, string label) where T : ToggleButton =>
        Look.All<T>(root).Where(b => b.GetType() == typeof(T) && Name(b).StartsWith(label + ": ", StringComparison.Ordinal)).ToList();

    private static bool Shows(FrameworkElement root, string text) =>
        Look.All<TextBlock>(root).Any(b => Look.Drawn(b) && Look.Says(b).Contains(text, StringComparison.Ordinal));

    private static List<Border> Badges(FrameworkElement root) =>
        Look.All<Border>(root).Where(b => Look.Drawn(b) && ReferenceEquals(b.Style, root.FindResource("Maba.Badge.Number"))).ToList();

    private static string BadgeText(Border badge) => Look.Says(Look.All<TextBlock>(badge).Single());

    [TestCase]
    public static void EveryKindOfControlHasATemplate()
    {
        var view = View(Vm(Kinds()));
        foreach (var kind in Enum.GetValues<SettingControl>())
            T.Check(view.TryFindResource("SettingControl." + kind) is DataTemplate);
        foreach (var key in new[] { "Tasks.SummaryCaption", "Tasks.SummaryNone", "Setting.Max", "Setting.Custom", "Setting.TimesFormat" })
            T.Check(Strings.Find(key) is { Length: > 0 });
    }

    [TestCase]
    public static void EachKindDrawsItsOwnControl()
    {
        var task = Vm(Kinds());
        var view = View(task);
        var on = Look.All<CheckBox>(view).Where(c => Name(c) == Label("on")).ToList();
        T.Check(on.Count == 1 && on[0].IsChecked == true && Look.Drawn(on[0]) &&
                ReferenceEquals(on[0].Style, view.FindResource("Maba.Switch")));
        if (on.Count == 1) on[0].IsChecked = false;
        T.Check(Json(task, "on") == "false");

        T.Check(string.Join("|", Segments<RadioButton>(view, "여러 개일 때").Select(r => r.Content)) == "모두 실행|하루에 하나씩");
        T.Check(string.Join("|", Segments<RadioButton>(view, Label("few")).Select(r => r.Content)) == "최대|1회|2회|3회");
        T.Check(string.Join("|", Segments<RadioButton>(view, Label("many")).Select(r => r.Content)) == "최대|직접 입력");
        T.Check(string.Join("|", Segments<RadioButton>(view, Label("pick")).Select(r => r.Content)) == "최고 단계|05");
        T.Check(string.Join("|", Segments<RadioButton>(view, Label("team")).Select(r => r.Content)) == "1|2|3|4");
        T.Check(Look.All<RadioButton>(view).Count() == 14 && Look.All<RadioButton>(view).All(Look.Drawn));
        T.Check(string.Join("", Segments<ToggleButton>(view, Label("presets")).Select(b => b.Content)) == "1234567");
        T.Check(string.Join("", Segments<ToggleButton>(view, Label("rooms")).Select(b => b.Content)) == "가나다");
        T.Check(Segments<ToggleButton>(view, Label("presets")).Concat(Segments<ToggleButton>(view, Label("rooms"))).All(Look.Drawn));

        var number = Look.All<NumberBox>(view).Where(n => Name(n) == Label("count")).ToList();
        T.Check(number.Count == 1 && Look.Drawn(number[0]) && number[0].Value == 2 && number[0].Minimum == 1 && number[0].Maximum == 9);
        var drop = Look.All<ComboBox>(view).Where(c => Name(c) == Label("stage")).ToList();
        T.Check(drop.Count == 1 && Look.Drawn(drop[0]) && drop[0].Items.Count == 2 && (string?)drop[0].SelectedValue == "highest");
        var names = Look.All<TextBox>(view).Where(b => Name(b) == Label("names")).ToList();
        T.Check(names.Count == 1 && Look.Drawn(names[0]));

        // A plain row: the label at the left, its control beside it, the hint with the label.
        var label = Look.All<TextBlock>(view).First(b => Look.Says(b).StartsWith("여러 개일 때", StringComparison.Ordinal));
        var bar = Segments<RadioButton>(view, "여러 개일 때")[0];
        T.Check(Look.Says(label).Contains("도움말", StringComparison.Ordinal));
        T.Check(Look.Box(label, view).Right <= Look.Box(bar, view).Left);
        T.Check(Look.Box(label, view).Top < Look.Box(bar, view).Bottom && Look.Box(bar, view).Top < Look.Box(label, view).Bottom);
        T.Check(!Look.All<SequencePanel>(view).Any(p => p.Children.Count > 0) && !Look.All<LiveRegion>(view).Any(Look.Drawn));
        T.Check(!Shows(view, Strings.Get("Tasks.NoSettings")));
        T.Check(Shows(View(Vm(Make.Task("t"))), Strings.Get("Tasks.NoSettings")));
    }

    [TestCase]
    public static void ABarWithOneChoiceKeepsExactlyOneSegmentOn()
    {
        var task = Vm(Kinds());
        var view = View(task);
        var few = Segments<RadioButton>(view, Label("few"));
        if (few.Count != 4) { T.Check(false); return; }
        T.Check(few[0].IsChecked == true && few.Count(r => r.IsChecked == true) == 1);
        T.Check(few.All(r => ReferenceEquals(r.Style, view.FindResource("Maba.Segment.Single"))));
        few[2].IsChecked = true;
        T.Check(Json(task, "few") == "2" && few.Count(r => r.IsChecked == true) == 1 && few[2].IsChecked == true);
        Setting(task, "few").IntValue = 3;                           // set from elsewhere: the bar follows
        T.Check(few.Count(r => r.IsChecked == true) == 1 && few[3].IsChecked == true);
        var team = Segments<RadioButton>(view, Label("team"));
        if (team.Count != 4) { T.Check(false); return; }
        team[2].IsChecked = true;
        T.Check(Json(task, "team") == "3" && team.Count(r => r.IsChecked == true) == 1);
        var mode = Segments<RadioButton>(view, "여러 개일 때");
        mode[1].IsChecked = true;
        T.Check(Json(task, "mode") == "true" && mode[0].IsChecked == false);
        var pick = Segments<RadioButton>(view, Label("pick"));
        pick[1].IsChecked = true;
        T.Check(Json(task, "pick") == "\"05\"" && pick[0].IsChecked == false);
    }

    [TestCase]
    public static void ABarWithSeveralChoicesSwitchesEachSegmentAlone()
    {
        var task = Vm(Kinds());
        var view = View(task);
        var presets = Segments<ToggleButton>(view, Label("presets"));
        if (presets.Count != 7) { T.Check(false); return; }
        T.Check(presets.All(b => ReferenceEquals(b.Style, view.FindResource("Maba.Segment.Multi")) && b.IsChecked == false));
        presets[2].IsChecked = true;
        presets[0].IsChecked = true;
        T.Check(Json(task, "presets") == """["1","3"]""" && presets.Count(b => b.IsChecked == true) == 2);
        presets[2].IsChecked = false;
        T.Check(Json(task, "presets") == """["1"]""");
        // Seven segments fit in a block at its smallest (320 px with its outline and padding).
        var bar = Look.Box((FrameworkElement)System.Windows.Media.VisualTreeHelper.GetParent(presets[0]), view);
        T.Check(presets.Sum(b => b.ActualWidth) <= 320 - 2 * 13 - 6 && presets.All(b => b.ActualWidth >= 24 && b.ActualHeight >= 24));
        T.Check(bar.Height < 40);                                    // one line

        var rooms = Segments<ToggleButton>(view, Label("rooms"));
        rooms[1].IsChecked = true;
        T.Check(Json(task, "rooms") == """["b"]""");
        // Each is the UI library's toggle button, filled while it is on.
        T.Check(rooms.All(b => ReferenceEquals(b.Style, view.FindResource(typeof(ToggleButton)))));
    }

    [TestCase]
    public static void ACheckListWrapsIntoLines()
    {
        var many = Enumerable.Range(1, 12).Select(i => "room" + i).ToArray();
        var task = Vm(Make.Task("t", "", Make.Setting("rooms", "list", choices: many, ui: "checklist")));
        var view = View(task, Narrow);
        var buttons = Segments<ToggleButton>(view, Label("rooms"));
        T.Check(buttons.Count == 12 && buttons.All(Look.Drawn));
        T.Check(buttons.Select(b => Look.Box(b, view).Top).Distinct().Count() > 1);
        T.Check(buttons.All(b => Look.Box(b, view).Right <= Narrow + 0.5 && Look.Box(b, view).Left >= 0));
    }

    // What a person does to a number field: types, then leaves it.
    // The framework tells a control that the keyboard has left it by calling OnLostFocus; without a shown
    // window nothing has the keyboard, so the call is made here.
    private static void Type(NumberBox field, string text)
    {
        field.Text = text;
        typeof(UIElement).GetMethod("OnLostFocus", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .Invoke(field, new object[] { new RoutedEventArgs(UIElement.LostFocusEvent, field) });
    }

    private static NumberBox Count(TaskSettingsView view) => Look.All<NumberBox>(view).First(n => Name(n) == Label("count"));

    // An emptied field has no number to save: the setting keeps the last one, and the field shows it again.
    [TestCase]
    public static void AnEmptiedNumberFieldKeepsTheSavedValue()
    {
        var task = Vm(Kinds());
        var view = View(task);
        var field = Count(view);
        Type(field, "4");
        T.Check(Json(task, "count") == "4");
        Type(field, "");
        T.Check(Json(task, "count") == "4" && field.Value == 4 && field.Text == "4");
        field.Value = null;
        T.Check(Json(task, "count") == "4" && field.Value == 4 && field.Text == "4");
        Type(field, "abc");
        T.Check(Json(task, "count") == "4" && field.Value == 4 && field.Text == "4");
    }

    // The setting "count" goes from 1 to 9.
    [TestCase]
    public static void ANumberOutsideTheRangeIsBroughtBack()
    {
        var task = Vm(Kinds());
        var view = View(task);
        var field = Count(view);
        Type(field, "50");
        T.Check(field.Value == 9 && Json(task, "count") == "9");
        Type(field, "-3");
        T.Check(field.Value == 1 && Json(task, "count") == "1");
        Type(field, "abc");
        T.Check(Json(task, "count") == "1");
        Type(field, "2.6");
        T.Check(Json(task, "count") is "2" or "3");   // a whole number, whichever way the field rounds
    }

    [TestCase]
    public static void ANumberFieldTakesWholeNumbersOnly()
    {
        var task = Vm(Kinds());
        var view = View(task);
        var settings = new SettingsView();
        using var model = RunOrderTests.Model(RunOrderTests.Saved());
        settings.DataContext = model;
        Look.Lay(settings, Wide);
        var fields = Look.All<NumberBox>(view).Concat(Look.Held<NumberBox>(settings)).ToList();
        T.Check(fields.Count >= 5);
        T.Check(fields.All(f => f.MaxDecimalPlaces == 0 && f.SmallChange == 1 && !f.ClearButtonEnabled));
        // The two step buttons are always there; the library takes them away from a field that is switched off.
        T.Check(fields.Any(f => f.IsEnabled) && fields.Any(f => !f.IsEnabled));
        T.Check(fields.Where(f => f.IsEnabled).All(f => f.SpinButtonPlacementMode == Wpf.Ui.Controls.NumberBoxSpinButtonPlacementMode.Inline));
    }

    // A screen reader says the label when a field takes the keyboard: each field of the program settings
    // carries the text of the label beside it.
    [TestCase]
    public static void EveryFieldOfTheProgramSettingsIsNamedByItsLabel()
    {
        Host.App();
        var settings = new SettingsView();
        using var model = RunOrderTests.Model(RunOrderTests.Saved());
        settings.DataContext = model;
        Look.Lay(settings, Wide);
        var field = Application.Current.FindResource("Maba.Field") as Style;
        var rows = Look.Held<HeaderedContentControl>(settings).Where(r => ReferenceEquals(r.Style, field)).ToList();
        T.Check(field != null && rows.Count >= 15);
        foreach (var row in rows)
        {
            // A clock time has two fields in its row: each says the label and which of the two it is.
            var named = row.Header is string label && label.Length > 0 && (row.Content is Panel panel
                ? panel.Children.OfType<ComboBox>().Select(Name).Distinct().Count(n => n.StartsWith(label + ", ", StringComparison.Ordinal)) == 2
                : row.Content is Control control && control is ComboBox or TextBox && Name(control) == label);
            if (!named) Console.WriteLine($"  not named: {row.Header}");
            T.Check(named);
        }
        // The label stands left of its field, in the column the hints are indented by.
        var first = rows.First(Look.Drawn);
        var inner = (FrameworkElement)first.Content;
        T.Check(Math.Abs(Look.Box(inner, first).Left - 170) < 0.5);
    }

    // The room a number field leaves for its text beside the two step buttons, against the width of its
    // largest number in the program's font.
    private static bool HoldsItsLargestNumber(NumberBox field)
    {
        var digits = new TextBlock { Text = new string('0', ((int)(field.Maximum)).ToString(System.Globalization.CultureInfo.InvariantCulture).Length) };
        digits.SetResourceReference(TextBlock.FontFamilyProperty, "Maba.Font");
        digits.SetResourceReference(TextBlock.FontSizeProperty, "Maba.Size.Body");
        digits.SetResourceReference(TextBlock.FontWeightProperty, "Maba.Weight.Body");
        digits.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var room = Look.All<ScrollViewer>(field).First().ViewportWidth;
        if (room < digits.DesiredSize.Width) Console.WriteLine($"  room {room:0.#} for {digits.Text} of {digits.DesiredSize.Width:0.#}");
        return digits.DesiredSize.Width > 5 && room >= digits.DesiredSize.Width;
    }

    private static SettingsView Settings(MainViewModel model)
    {
        Host.App();
        var settings = new SettingsView { DataContext = model };
        Look.Lay(settings, Wide);
        Look.Settle();
        Look.Lay(settings, Wide);
        return settings;
    }

    [TestCase]
    public static void TheNumberFieldsOfTheProgramSettingsShowTheirNumbers()
    {
        using var model = RunOrderTests.Model(RunOrderTests.Saved());
        foreach (var controller in new[] { "steam", "adb" })
        {
            model.Controller = controller;
            var fields = Look.All<NumberBox>(Settings(model)).Where(Look.Drawn).ToList();
            T.Check(fields.Count >= 2);
            foreach (var field in fields) T.Check(HoldsItsLargestNumber(field));
        }
    }

    // A text stands whole in a closed drop-down: left of the arrow, and not cut.
    private static bool ShowsItsChoice(ComboBox drop)
    {
        var text = Look.All<TextBlock>(drop).FirstOrDefault(t => Look.Drawn(t) && Look.Says(t).Length > 0);
        if (text is null) return false;
        var whole = new TextBlock { Text = Look.Says(text), FontFamily = text.FontFamily, FontSize = text.FontSize, FontWeight = text.FontWeight };
        whole.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var ok = whole.DesiredSize.Width > 5 && whole.DesiredSize.Width <= text.ActualWidth + 0.5 && Look.Box(text, drop).Right <= drop.ActualWidth - 24;
        if (!ok) Console.WriteLine($"  {Name(drop)}: \"{whole.Text}\" is {whole.DesiredSize.Width:0.#}, shown {text.ActualWidth:0.#} up to {Look.Box(text, drop).Right:0.#} of {drop.ActualWidth:0.#}");
        return ok;
    }

    // The drop-downs and number fields share one width, made for their longest text and not for the pane.
    [TestCase]
    public static void TheDropDownsOfTheProgramSettingsHaveOneFittingWidth()
    {
        using var model = RunOrderTests.Model(RunOrderTests.Saved());
        foreach (var controller in new[] { "steam", "adb" })
        {
            model.Controller = controller;
            model.StartEmulator = true;
            var settings = Settings(model);
            var fields = Look.All<Control>(settings).Where(c => c is ComboBox or NumberBox && Look.Drawn(c) && c.Width > 100).ToList();
            T.Check(fields.Count >= 7 && fields.All(f => f.ActualWidth == 240));
            foreach (var drop in fields.OfType<ComboBox>().Where(d => !d.IsEditable))
            {
                var chosen = drop.SelectedIndex;
                for (var i = 0; i < drop.Items.Count; ++i)
                {
                    drop.SelectedIndex = i;
                    drop.UpdateLayout();
                    T.Check(ShowsItsChoice(drop));
                }
                drop.SelectedIndex = chosen;
            }
        }
    }

    // A clock time is two short drop-downs, hour and minute, with what it is in local time beside it.
    [TestCase]
    public static void AClockTimeIsChosenFromTwoShortDropDowns()
    {
        using var model = RunOrderTests.Model(RunOrderTests.Saved());
        model.ScheduleEnabled = true;
        model.ScheduleMode = "clock";
        model.ResetHourUtc = 19;
        model.ResetMinuteUtc = 5;
        var settings = Settings(model);
        ComboBox Drop(string key) => Look.All<ComboBox>(settings).Single(c => Name(c) == Strings.Get(key));
        var hour = Drop("Settings.ResetHour");
        var minute = Drop("Settings.ResetMinute");
        T.Check(hour.Items.Count == 24 && (string)hour.SelectedItem == "19" && minute.Items.Count == 60 && (string)minute.SelectedItem == "05");
        var local = Look.All<TextBlock>(settings).Single(t => t.Text == model.ResetLocalText);
        T.Check(Look.Box(local, settings).Left >= Look.Box(minute, settings).Right && Look.Box(local, settings).Top < Look.Box(minute, settings).Bottom
                && Look.Box(local, settings).Bottom > Look.Box(minute, settings).Top);
        foreach (var drop in new[] { hour, minute, Drop("Settings.ClockHour"), Drop("Settings.ClockMinute") })
        {
            T.Check(Look.Drawn(drop) && drop.ActualWidth is >= 60 and <= 90);
            drop.SelectedIndex = drop.Items.Count - 1;
            drop.UpdateLayout();
            T.Check(ShowsItsChoice(drop));
        }
        T.Check(model is { ResetHourUtc: 23, ResetMinuteUtc: 59, ScheduleHour: 23, ScheduleMinute: 59 });
    }

    // A time in the settings file that no clock has: the nearest one is used.
    [TestCase]
    public static void ASavedTimeOutsideTheClockIsBroughtBack()
    {
        var saved = RunOrderTests.Saved();
        (saved.ResetHourUtc, saved.ResetMinuteUtc, saved.ScheduleHour, saved.ScheduleMinute) = (30, -4, -1, 75);
        using var model = RunOrderTests.Model(saved);
        T.Check(model is { ResetHourUtc: 23, ResetMinuteUtc: 0, ScheduleHour: 0, ScheduleMinute: 59 });
    }

    // The largest numbers of the task settings have three digits.
    [TestCase]
    public static void TheNumberFieldsOfATaskShowTheirNumbers()
    {
        var task = Vm(Make.Task("t", "", Make.Setting("price", "int", 30, 0, 500), Make.Setting("runs", "int", 0, 0, 150, zeroIs: "max")),
                      """{"runs":150}""");
        var view = View(task);
        Look.Settle();
        Look.Lay(view, Wide);
        var fields = Look.All<NumberBox>(view).Where(Look.Drawn).ToList();
        T.Check(fields.Count == 2);
        foreach (var field in fields) T.Check(HoldsItsLargestNumber(field));
    }

    [TestCase]
    public static void TheNumberFieldShowsOnlyWithItsSegment()
    {
        var task = Vm(Kinds());
        var view = View(task);
        var many = Segments<RadioButton>(view, Label("many"));
        NumberBox? Field() => Look.All<NumberBox>(view).FirstOrDefault(n => Name(n) == Label("many"));
        T.Check(many.Count == 2 && many[0].IsChecked == true && !Look.Drawn(Field()));
        if (many.Count != 2) return;
        many[1].IsChecked = true;
        Look.Lay(view, Wide);
        var field = Field();
        T.Check(Look.Drawn(field) && field!.Value == 1 && field.Minimum == 1 && field.Maximum == 50 && Json(task, "many") == "1");
        if (field is null) return;
        field.Value = 7;
        T.Check(Json(task, "many") == "7");
        many[0].IsChecked = true;
        Look.Lay(view, Wide);
        T.Check(!Look.Drawn(Field()) && Json(task, "many") == "0" && many[1].IsChecked == false);
    }

    [TestCase]
    public static void ABlockHasItsNumberTitleAndSwitchAndHidesItsRowsWhileOff()
    {
        var task = Vm(Make.MissionTask());
        var view = View(task);
        var panel = Look.All<SequencePanel>(view).Single();
        T.Check(panel.Children.Count == 2 && panel.IsSequence);
        if (panel.Children.Count != 2) return;
        var batch = (FrameworkElement)panel.Children[0];
        var sweep = (FrameworkElement)panel.Children[1];
        T.Check(Look.All<Border>(batch).Any(b => ReferenceEquals(b.Style, view.FindResource("Maba.Block"))));
        T.Check(Badges(batch).Count == 1 && BadgeText(Badges(batch)[0]) == "1" && BadgeText(Badges(sweep).Single()) == "2");
        T.Check(Shows(batch, "일괄 소탕") && Shows(sweep, "남은 AP 소탕"));
        var switches = Look.All<CheckBox>(view).Where(c => ReferenceEquals(c.Style, view.FindResource("Maba.Switch"))).ToList();
        T.Check(string.Join("|", switches.Select(Name)) == "일괄 소탕|남은 AP 소탕" && switches.All(s => s.IsChecked == true && Look.Drawn(s)));

        // The rows: label with its hint, the control under it; the block's switch is not a row.
        var label = Look.All<TextBlock>(batch).First(b => Look.Says(b).StartsWith("프리셋", StringComparison.Ordinal));
        var presets = Segments<ToggleButton>(batch, "프리셋");
        T.Check(Look.Says(label).Contains("게임 화면 왼쪽부터 센 번호", StringComparison.Ordinal) && presets.Count == 7);
        T.Check(Look.Box(label, view).Bottom <= Look.Box(presets[0], view).Top);
        T.Check(Segments<RadioButton>(batch, "여러 개일 때").Count == 2 && Segments<RadioButton>(batch, "단계별 횟수").Count == 4 &&
                Segments<RadioButton>(batch, "실행 조건").Count == 2 && Segments<RadioButton>(sweep, "횟수").Count == 2 &&
                Look.All<ComboBox>(sweep).Count(c => Name(c) == "단계") == 1 && Segments<RadioButton>(sweep, "실행 조건").Count == 2);

        // No preset chosen: the block says so while it is on.
        const string warning = "프리셋을 하나 이상 골라야 실행합니다";
        T.Check(Shows(batch, warning) && !Shows(sweep, warning));
        presets[0].IsChecked = true;
        Look.Lay(view, Wide);
        T.Check(!Shows(batch, warning));
        presets[0].IsChecked = false;
        switches[0].IsChecked = false;
        Look.Lay(view, Wide);
        T.Check(!task.Groups[0].IsOn && !Shows(batch, warning) && !presets.Any(Look.Drawn) && !Shows(batch, "여러 개일 때"));
        T.Check(Shows(batch, "일괄 소탕") && Look.Drawn(switches[0]) && Shows(sweep, "횟수"));
        T.Check(batch.ActualHeight < sweep.ActualHeight);            // the block that is off is only its header
    }

    [TestCase]
    public static void BlocksStandSideBySideWhileEachGets320AndOneUnderTheOtherBelowThat()
    {
        var view = View(Vm(Make.MissionTask()), Wide);
        var panel = Look.All<SequencePanel>(view).Single();
        Rect Block(int i) => Look.Box((FrameworkElement)panel.Children[i], view);
        T.Check(!panel.IsStacked && Block(0).Top == Block(1).Top && Block(0).Right < Block(1).Left);
        T.Check(Block(0).Width >= 320 && Math.Abs(Block(0).Width - Block(1).Width) < 0.5 && Block(1).Right <= Wide + 0.5);
        // Nothing is drawn between them: the numbers say which comes first.
        T.Check(Math.Abs(Block(1).Left - Block(0).Right - 12) < 0.5 && System.Windows.Media.VisualTreeHelper.GetDrawing(panel) is null);
        Look.Lay(view, Narrow);
        T.Check(panel.IsStacked && Block(0).Bottom < Block(1).Top && Block(0).Left == Block(1).Left);
        T.Check(Math.Abs(Block(1).Top - Block(0).Bottom - 12) < 0.5 && System.Windows.Media.VisualTreeHelper.GetDrawing(panel) is null);
        T.Check(Math.Abs(Block(0).Width - Narrow) < 0.5 && Math.Abs(Block(1).Width - Narrow) < 0.5);

        // The edge, on the panel alone.
        var edge = new SequencePanel { IsSequence = true, MinItemWidth = 320, Gap = 28 };
        edge.Children.Add(new Border { Height = 40 });
        edge.Children.Add(new Border { Height = 90 });
        Look.Lay(edge, 668);
        T.Check(!edge.IsStacked && edge.DesiredSize.Height == 90);
        Look.Lay(edge, 667);
        T.Check(edge.IsStacked && edge.DesiredSize.Height == 40 + 28 + 90);
        edge.IsSequence = false;                                     // blocks that are no sequence never share a line
        Look.Lay(edge, 900);
        T.Check(edge.IsStacked && edge.DesiredSize.Height == 40 + 28 + 90);
        var one = new SequencePanel { IsSequence = true };
        one.Children.Add(new Border { Height = 40 });
        Look.Lay(one, 200);
        T.Check(one.DesiredSize.Height == 40 && ((FrameworkElement)one.Children[0]).ActualWidth == 200);
        Look.Lay(new SequencePanel(), 200);                          // nothing in it: nothing to draw, no error
    }

    [TestCase]
    public static void TheSummaryLineShowsTheStepsAndIsReadOutWhenItChanges()
    {
        var task = Vm(Make.MissionTask(), """{"batch_presets":["1","3"]}""");
        var view = View(task);
        var region = Look.All<LiveRegion>(view).Single();
        T.Check(Look.Drawn(region) && Shows(view, Strings.Get("Tasks.SummaryCaption")));
        T.Check(Name(region) == "1 일괄 소탕 · 프리셋 1, 3 · 최대 → 2 남은 AP 소탕 · 최고 단계 · 최대");
        T.Check(AutomationProperties.GetLiveSetting(region) == AutomationLiveSetting.Polite && !region.Focusable);
        var peer = UIElementAutomationPeer.CreatePeerForElement(region);
        T.Check(peer.GetName() == task.SummaryText && peer.GetLiveSetting() == AutomationLiveSetting.Polite &&
                peer.GetAutomationControlType() == AutomationControlType.Text && (peer.GetChildren()?.Count ?? 0) == 0);

        T.Check(string.Join(",", Badges(region).Select(BadgeText)) == "1,2");
        T.Check(Shows(region, "일괄 소탕 · 프리셋 1, 3 · 최대") && Shows(region, "남은 AP 소탕 · 최고 단계 · 최대"));
        T.Check(Look.All<Path>(region).Count(Look.Drawn) == 1);     // one arrow, between the two steps
        var steps = Look.All<ContentPresenter>(region).Where(p => p.Content is SummaryStep).ToList();
        T.Check(steps.Count == 2 && Look.Box(steps[0], view).Top == Look.Box(steps[1], view).Top);

        task.Groups[0].Switch!.BoolValue = false;
        Look.Lay(view, Wide);
        T.Check(Name(region) == "2 남은 AP 소탕 · 최고 단계 · 최대" && string.Join(",", Badges(region).Select(BadgeText)) == "2");
        T.Check(Look.All<Path>(region).Count(Look.Drawn) == 0 && !Shows(region, Strings.Get("Tasks.SummaryNone")));
        task.Groups[1].Switch!.BoolValue = false;
        Look.Lay(view, Wide);
        T.Check(Name(region) == Strings.Get("Tasks.SummaryNone") || Name(region) == "지금 설정으로는 아무것도 하지 않습니다.");
        T.Check(Badges(region).Count == 0 && Shows(region, Strings.Get("Tasks.SummaryNone")));
    }

    [TestCase]
    public static void TheSummaryLineBreaksBetweenTwoStepsBeforeItBreaksInsideOne()
    {
        var task = Vm(Make.MissionTask(),
                      """{"batch_presets":["1","2","3","4","5","6","7"],"batch_rotate":true,"batch_runs":2,"batch_only_campaign":true}""");
        var view = View(task, Narrow);
        var region = Look.All<LiveRegion>(view).Single();
        var steps = Look.All<ContentPresenter>(region).Where(p => p.Content is SummaryStep).ToList();
        if (steps.Count != 2) { T.Check(false); return; }
        T.Check(Look.Box(steps[1], view).Top >= Look.Box(steps[0], view).Bottom && Look.Box(steps[1], view).Left == Look.Box(steps[0], view).Left);
        T.Check(steps.All(s => Look.Box(s, view).Right <= Narrow + 0.5));
        T.Check(Look.Box(steps[0], view).Height < 32);               // the first step still fits on one line here
        Look.Lay(view, 300);                                         // narrower than a step: it wraps inside, nothing is cut
        T.Check(steps.All(s => Look.Box(s, view).Right <= 300.5) && Look.Box(steps[0], view).Height > 32);
    }

    [TestCase]
    public static void TheKeyboardEntersABarOnceAndMovesInsideWithTheArrowKeys()
    {
        var view = View(Vm(Kinds()));
        var bars = Look.All<ItemsControl>(view).Where(i => i.ItemsSource is IEnumerable<SegmentItem>).ToList();
        T.Check(bars.Count == 7);                                    // mode, team, few, many, pick, presets, rooms
        foreach (var bar in bars)
        {
            T.Check(KeyboardNavigation.GetTabNavigation(bar) == KeyboardNavigationMode.Once);
            T.Check(KeyboardNavigation.GetDirectionalNavigation(bar) == KeyboardNavigationMode.Contained);
            T.Check(!bar.IsTabStop && Look.All<ToggleButton>(bar).All(b => b.Focusable));
        }
    }

    [TestCase]
    public static void TheTaskPaneHoldsTheSettingsAndLocksThemDuringARun()
    {
        Host.App();
        using var model = RunOrderTests.Model(RunOrderTests.Saved());
        model.ShowTasks(new[] { Make.Task("before", "first"), Make.MissionTask(), Make.Task("info", "last") });
        model.SelectedTask = model.MiddleTasks[0];
        var view = RunOrderTests.Screen(model).View;
        var settings = Look.All<TaskSettingsView>(view).ToList();
        T.Check(settings.Count == 1 && ReferenceEquals(settings[0].DataContext, model.SelectedTask) && Look.Drawn(settings[0]));
        if (settings.Count != 1) return;
        T.Check(settings[0].IsEnabled && Look.All<SequencePanel>(settings[0]).Single().Children.Count == 2);
        model.IsRunning = true;
        T.Check(!settings[0].IsEnabled);
    }
}
