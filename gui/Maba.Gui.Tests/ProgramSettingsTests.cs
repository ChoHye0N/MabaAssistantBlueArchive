// SPDX-License-Identifier: AGPL-3.0-only
// SPDX-FileCopyrightText: 2026 MabaAssistantBlueArchive contributors
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Maba.Gui.ViewModels;
using Maba.Gui.Views;

namespace Maba.Gui.Tests;

// The settings tab: groups apart from each other, and small print that is easy to read.
public static class ProgramSettingsTests
{
    private const double Wide = 733;

    // The screen for a target and a kind of schedule, everything on it that a release shows.
    private static SettingsView Screen(MainViewModel model, string controller, string mode)
    {
        (model.Controller, model.ScheduleMode) = (controller, mode);
        (model.ResourceUpdatesSupported, model.DataRoot) = (true, "data");
        var view = new SettingsView { DataContext = model };
        Look.Lay(view, Wide);
        Look.Settle();
        Look.Lay(view, Wide);
        return view;
    }

    private static void EachScreen(Action<SettingsView> look)
    {
        Host.App();
        using var model = RunOrderTests.Model(RunOrderTests.Saved());
        foreach (var controller in new[] { "steam", "adb" })
            foreach (var mode in new[] { "reset", "clock" }) look(Screen(model, controller, mode));
    }

    private static double Size(string key) => (double)Application.Current.FindResource(key);

    private static List<TextBlock> Titles(FrameworkElement view) =>
        Look.All<TextBlock>(view).Where(t => Look.Drawn(t) && t.FontSize == Size("Maba.Size.Title")).ToList();

    private static List<Border> Lines(FrameworkElement view) =>
        Look.All<Border>(view).Where(b => Look.Drawn(b) && b.ActualHeight == 1 && b.ActualWidth > 300).ToList();

    // Every group has a title, and a line over it unless it is the first.
    [TestCase]
    public static void ALineStandsBetweenTwoGroups() => EachScreen(view =>
    {
        var titles = Titles(view);
        T.Check(titles.Select(t => t.Text).SequenceEqual(
            new[] { "General", "Connection", "Launch", "Run", "Updates", "Data", "Schedule" }.Select(k => Strings.Get("Settings." + k))));
        var lines = Lines(view);
        T.Check(lines.Count == titles.Count);                        // one over each but the first, one over the closing text
        var rule = ((SolidColorBrush)Application.Current.FindResource("Maba.Rule")).Color;
        T.Check(lines.All(l => l.Background is SolidColorBrush paint && paint.Color == rule));
        for (var i = 1; i < titles.Count && i <= lines.Count; ++i)
        {
            var above = Look.Box(titles[i], view).Top - Look.Box(lines[i - 1], view).Bottom;
            T.Check(above is >= 12 and <= 24 && Look.Box(titles[i - 1], view).Bottom < Look.Box(lines[i - 1], view).Top);
        }
        T.Check(lines.All(l => l.ActualWidth == 680));               // the width of the column, whatever it holds
    });

    // Titles, labels, check boxes and lines begin at one edge.
    [TestCase]
    public static void EverythingBeginsAtOneEdge() => EachScreen(view =>
    {
        var edge = Look.Box(Titles(view)[0], view).Left;
        foreach (var box in Look.All<CheckBox>(view).Where(Look.Drawn))
        {
            var mark = Look.All<Border>(box).First(b => Look.Drawn(b) && b.ActualWidth is >= 16 and <= 24);
            T.Check(Math.Abs(Look.Box(mark, view).Left - edge) < 0.5);
        }
        T.Check(Lines(view).All(l => Look.Box(l, view).Left == edge));
        T.Check(Look.All<HeaderedContentControl>(view).Where(Look.Drawn).All(f => Math.Abs(Look.Box(f, view).Left - edge) < 0.5));
    });

    private static string[] LongTexts(MainViewModel model) =>
        new[] { "CaptureHint", "AdbSerialHint", "EmulatorPathHint", "StartWaitHint", "BackKeycodeHint", "GameLanguageHint" }
            .Select(k => Strings.Get("Settings." + k)).Append(model.AfterRunHint).ToArray();

    // An explanation of one line is drawn; a longer one waits behind the mark beside the label and says
    // one thing a line.
    [TestCase]
    public static void ALongExplanationWaitsBehindAMark()
    {
        var behind = new HashSet<string>();
        string[] texts = [];
        EachScreen(view =>
        {
            texts = LongTexts((MainViewModel)view.DataContext);
            foreach (var field in Look.All<HeaderedContentControl>(view).Where(Look.Drawn))
                foreach (var mark in Look.All<InfoMark>(field).Where(Look.Drawn))
                {
                    behind.Add(mark.Text);
                    var lines = mark.Text.Split('\n');
                    T.Check(lines.Length > 1 && lines.All(l => l.Trim().Length > 0 && !l.Contains(". ")));
                    var (at, label) = (Look.Box(mark, view), Look.Box(Look.All<NotedText>(field).First(), view));
                    T.Check(at.Left - label.Right is >= 0 and <= 8 && at.Right <= Look.Box(field, view).Left + 170);
                    T.Check(Math.Abs((at.Top + at.Bottom - label.Top - label.Bottom) / 2) <= 1);
                    // The tool tip keeps the lines of the text: it breaks none of them again.
                    var tip = (ToolTip)mark.ToolTip;
                    tip.Measure(new Size(900, 900));
                    tip.Arrange(new Rect(tip.DesiredSize));
                    var told = (TextBlock)tip.Content;
                    if (told.ActualHeight != lines.Length * told.LineHeight) Console.WriteLine($"  broken again: {lines[0]}");
                    T.Check(told.ActualHeight == lines.Length * told.LineHeight && told.TextAlignment == TextAlignment.Left);
                }
            foreach (var print in Look.All<TextBlock>(view).Where(t => Look.Drawn(t) && t.FontSize == Size("Maba.Size.Caption")
                                                                       && t.Text != Strings.Get("About.Disclaimer")))
            {
                if (print.Text.Contains('\n') || print.ActualHeight > 25) Console.WriteLine($"  more than one line is drawn: {print.Text}");
                T.Check(!print.Text.Contains('\n') && print.ActualHeight <= 25);
            }
        });
        foreach (var text in texts)
        {
            if (!behind.Contains(text)) Console.WriteLine($"  no mark for: {text.Split('\n')[0]}");
            T.Check(behind.Contains(text));
        }
        T.Check(behind.Count == texts.Length);
    }

    // The mark answers the pointer, the keyboard and a screen reader, also while the settings are locked.
    [TestCase]
    public static void TheMarkTellsItsText()
    {
        Host.App();
        var mark = new InfoMark { About = "x", Text = "one\ntwo" };
        var locked = new StackPanel { IsEnabled = false, Children = { mark } };
        Look.Lay(locked, 200);
        T.Check(Look.Drawn(mark) && mark is { ActualWidth: >= 24, ActualHeight: >= 24 });
        T.Check(mark.ToolTip is ToolTip { Content: TextBlock { Text: "one\ntwo", TextWrapping: TextWrapping.Wrap } });
        T.Check(ToolTipService.GetInitialShowDelay(mark) <= 300 && ToolTipService.GetShowDuration(mark) >= 60000);
        T.Check(mark.IsEnabled && mark.Focusable && mark.IsTabStop && mark.FocusVisualStyle == Application.Current.FindResource("Maba.Focus.Small"));
        var peer = System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(mark);
        T.Check(peer?.GetName() == Strings.Format("Settings.AboutField", "x") && peer.GetHelpText() == "one\ntwo");
        mark.Text = "";
        Look.Lay(locked, 200);
        T.Check(!Look.Drawn(mark));
    }

    // The small print under a check box starts where the text of the box starts, under a field where the field starts.
    [TestCase]
    public static void SmallPrintStandsUnderWhatItExplains() => EachScreen(view =>
    {
        var last = Look.All<TextBlock>(view).Last(t => Look.Drawn(t) && t.Text == Strings.Get("About.Disclaimer"));
        foreach (var hint in Look.All<TextBlock>(view).Where(t => Look.Drawn(t) && t.Parent is StackPanel { Orientation: Orientation.Vertical }
                                                                  && t.FontSize == Size("Maba.Size.Caption") && t != last))
        {
            var box = Look.Box(hint, view);
            var over = Look.All<Control>(view).Where(c => Look.Drawn(c) && c is CheckBox or ComboBox or TextBox && Look.Box(c, view).Bottom <= box.Top + 0.5)
                .OrderBy(c => Look.Box(c, view).Bottom).ThenByDescending(c => Look.Box(c, view).Left).Last();
            var start = over is CheckBox ? Look.All<NotedText>(over).First() : (FrameworkElement)over;
            if (Math.Abs(Look.Box(start, view).Left - box.Left) > 1)
                Console.WriteLine($"  \"{hint.Text.Split('\n')[0]}\" from {box.Left:0.#}, what it explains from {Look.Box(start, view).Left:0.#}");
            T.Check(Math.Abs(Look.Box(start, view).Left - box.Left) <= 1);
            T.Check(box.Top - Look.Box(over, view).Bottom <= 8);
        }
    });
}
