// SPDX-License-Identifier: AGPL-3.0-only
// SPDX-FileCopyrightText: 2026 MabaAssistantBlueArchive contributors
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Maba.Gui.ViewModels;
using Maba.Gui.Views;
using NumberBox = Wpf.Ui.Controls.NumberBox;

namespace Maba.Gui.Tests;

// The program's settings screen: fields named by their labels and wide enough for what they hold.
public static class SettingsViewTests
{
    private const double Wide = 733;   // the pane of a 1180 px window

    private static string Name(DependencyObject element) => AutomationProperties.GetName(element);

    [TestCase]
    public static void ANumberFieldTakesWholeNumbersOnly()
    {
        Host.App();
        var settings = new SettingsView();
        using var model = RunOrderTests.Model(RunOrderTests.Saved());
        settings.DataContext = model;
        Look.Lay(settings, Wide);
        var fields = Look.Held<NumberBox>(settings).ToList();
        T.Check(fields.Count >= 4);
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
}
