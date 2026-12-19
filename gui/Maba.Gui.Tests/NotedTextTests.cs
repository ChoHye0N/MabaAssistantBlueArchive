// SPDX-License-Identifier: AGPL-3.0-only
// SPDX-FileCopyrightText: 2026 MabaAssistantBlueArchive contributors
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using Maba.Gui.ViewModels;
using Maba.Gui.Views;

namespace Maba.Gui.Tests;

// A note stands beside its label in smaller, paler text. The string table holds it under the label's
// key with ".Note", and no label carries it in parentheses (tools/check_ui_strings.py).
public static class NotedTextTests
{
    private static Color Muted => ((SolidColorBrush)Application.Current.FindResource("Maba.Muted")).Color;
    private static double Caption => (double)Application.Current.FindResource("Maba.Size.Caption");

    private static (Rect Label, Rect Note, List<TextBlock> Parts) Laid(string label, string note, double width)
    {
        Host.App();
        var text = new NotedText { Label = label, Note = note };
        text.SetResourceReference(TextElement.FontSizeProperty, "Maba.Size.Body");
        Look.Lay(text, width);
        var parts = Look.All<TextBlock>(text).Where(Look.Drawn).ToList();
        return (parts.Count > 0 ? Look.Box(parts[0], text) : default, parts.Count > 1 ? Look.Box(parts[1], text) : default, parts);
    }

    [TestCase]
    public static void TheNoteStandsBesideTheLabelSmallerAndPaler()
    {
        var (label, note, parts) = Laid("구매 횟수", "1회 120 AP", 240);
        T.Check(parts.Count == 2 && parts[0].Text == "구매 횟수" && parts[1].Text == "1회 120 AP");
        if (parts.Count != 2) return;
        T.Check(note.Left >= label.Right + 4 && note.Top >= label.Top && note.Bottom <= label.Bottom + 0.5);
        T.Check(parts[1].FontSize == Caption && parts[0].FontSize > Caption);
        T.Check(parts[1].Foreground is SolidColorBrush paint && paint.Color == Muted);
    }

    [TestCase]
    public static void ANoteThatDoesNotFitMovesUnderTheLabelAsAWhole()
    {
        var (label, note, parts) = Laid("1호점 초대 학생", "우선순위 순", 130);
        T.Check(parts.Count == 2 && note.Left == label.Left && note.Top >= label.Bottom - 0.5);
        T.Check(note.Height > 0 && note.Height < 1.6 * Caption);    // one line: not broken inside
    }

    [TestCase]
    public static void ALabelWithoutANoteStandsAlone()
    {
        var (_, _, parts) = Laid("구매 횟수", "", 240);
        T.Check(parts.Count == 1);
    }

    // A check box greys its text while a run locks the settings: the note must not stand out then.
    [TestCase]
    public static void ALockedNoteFades()
    {
        Host.App();
        var text = new NotedText { Label = "리소스 자동 업데이트", Note = "숙제 데이터, 템플릿" };
        var locked = new StackPanel { IsEnabled = false, Children = { text } };
        Look.Lay(locked, 400);
        var note = Look.All<TextBlock>(text).Last();
        T.Check(note.Opacity is > 0.3 and < 0.7);
        locked.IsEnabled = true;
        T.Check(note.Opacity == 1);
    }

    private static MainViewModel Model() => RunOrderTests.Model(RunOrderTests.Saved());

    private static readonly string[] OfChoices = { "Settings.UiLanguage.Auto", "Settings.Auto", "Settings.Controller.Adb" };

    private static List<string> Keys(string start) => Application.Current.Resources.MergedDictionaries
        .Where(d => d.Contains("Settings.Theme")).SelectMany(d => d.Keys.OfType<string>())
        .Where(k => k.StartsWith(start, StringComparison.Ordinal) && k.EndsWith(".Note", StringComparison.Ordinal))
        .Select(k => k[..^".Note".Length]).Distinct().ToList();

    // Every note of the program settings is drawn beside its label, and a screen reader gets it as the
    // control's help text while the name stays the bare label.
    [TestCase]
    public static void TheProgramSettingsShowTheirNotes()
    {
        Host.App();
        using var model = Model();
        model.ResourceUpdatesSupported = true;
        var noted = new HashSet<string>();
        var helped = new HashSet<string>();
        foreach (var controller in new[] { "steam", "adb" })
            foreach (var mode in new[] { "reset", "clock" })
            {
                (model.Controller, model.ScheduleMode) = (controller, mode);
                var view = new SettingsView { DataContext = model };
                Look.Lay(view, 733);
                Look.Settle();
                Look.Lay(view, 733);
                foreach (var text in Look.All<NotedText>(view).Where(Look.Drawn)) noted.Add(text.Label + "|" + text.Note);
                foreach (var control in Look.All<Control>(view).Where(Look.Drawn))
                    if (UIElementAutomationPeer.CreatePeerForElement(control) is { } peer && peer.GetHelpText().Length > 0)
                        helped.Add(peer.GetName().Split(", ")[0] + "|" + peer.GetHelpText());
            }
        var keys = Keys("Settings.").Except(OfChoices).ToList();
        T.Check(keys.Count >= 8);
        foreach (var key in keys)
        {
            var pair = Strings.Get(key) + "|" + Strings.Get(key + ".Note");
            if (!noted.Contains(pair) || !helped.Contains(pair)) Console.WriteLine($"  {key}: drawn {noted.Contains(pair)}, told {helped.Contains(pair)}");
            T.Check(noted.Contains(pair) && helped.Contains(pair));
        }
    }

    // A choice carries its note into the closed drop-down, left of the arrow.
    [TestCase]
    public static void AChoiceShowsItsNote()
    {
        Host.App();
        using var model = Model();
        var seen = new HashSet<string>();
        foreach (var controller in new[] { "steam", "adb" })
        {
            model.Controller = controller;
            var view = new SettingsView { DataContext = model };
            Look.Lay(view, 733);
            Look.Settle();
            Look.Lay(view, 733);
            foreach (var drop in Look.All<ComboBox>(view).Where(Look.Drawn))
                foreach (var choice in drop.Items.OfType<Choice>().Where(c => c.Note.Length > 0).ToList())
                {
                    var before = drop.SelectedItem;
                    drop.SelectedItem = choice;
                    drop.UpdateLayout();
                    var text = Look.All<NotedText>(drop).FirstOrDefault(Look.Drawn);
                    var note = text is null ? null : Look.All<TextBlock>(text).LastOrDefault(Look.Drawn);
                    T.Check(text?.Label == choice.Label && note?.Text == choice.Note && Look.Box(note, drop).Right <= drop.ActualWidth - 24
                            && Look.Box(note, drop).Bottom <= drop.ActualHeight);
                    T.Check(drop.Text == choice.Label);
                    seen.Add(choice.Label + "|" + choice.Note);
                    drop.SelectedItem = before;
                }
        }
        foreach (var key in OfChoices) T.Check(seen.Contains(Strings.Get(key) + "|" + Strings.Get(key + ".Note")));
    }

    // The row of the list and the heading carry the note of the name, the description its own.
    [TestCase]
    public static void ATaskShowsTheNotesOfItsNameAndItsDescription()
    {
        Host.App();
        using var model = Model();
        model.ShowTasks([Make.Task("buy_ap"), Make.Task("circle"), Make.Task("cafe")]);
        var buy = model.AllTasks.Single(t => t.Id == "buy_ap");
        var circle = model.AllTasks.Single(t => t.Id == "circle");
        T.Check(buy.Name == Strings.Get("Task.buy_ap") && buy.Note == Strings.Find("Task.buy_ap.Note") && buy.DescriptionNote == "");
        T.Check(circle.Note == "" && circle.Description == Strings.Get("TaskInfo.circle") && circle.DescriptionNote == Strings.Find("TaskInfo.circle.Note"));
        model.SelectedTask = buy;
        var (view, rows) = RunOrderTests.Screen(model);
        bool Noted(FrameworkElement at, string note) => note.Length > 0 && Look.All<TextBlock>(at).Any(t =>
            Look.Drawn(t) && t.Text == note && t.FontSize == Caption && t.Foreground is SolidColorBrush paint && paint.Color == Muted);
        var row = rows.Single(r => r.DataContext == buy);
        T.Check(Noted(row, buy.Note) && row.ActualHeight <= 36 && AutomationProperties.GetName(row) == buy.Name);
        T.Check(Look.All<TextBlock>(view).Count(t => Look.Drawn(t) && t.Text == buy.Note) == 2);    // the row and the heading
        model.SelectedTask = circle;
        Look.Settle();
        view.UpdateLayout();
        T.Check(Noted(view, circle.DescriptionNote));
    }

    // The status bar names where to look, beside the status; the next status takes it away.
    [TestCase]
    public static void TheStatusCarriesItsNote()
    {
        Host.App();
        using var model = Model();
        model.NotifyOnFinish = false;
        void Finish(bool ok) => model.OnCoreEvent(Make.Json(
            $$"""{"type":"run","status":"finished","ok":{{(ok ? "true" : "false")}},"cancelled":false,"error":""}"""));
        Finish(ok: false);
        T.Check(model.StatusText == Strings.Get("Status.FinishedWithErrors") && model.StatusNote == Strings.Find("Status.FinishedWithErrors.Note"));
        var window = new MainWindow { DataContext = model };
        Look.Settle();
        T.Check(Look.Held<TextBlock>(window).Any(t => t.Text.Length > 0 && t.Text == model.StatusNote));
        Finish(ok: true);
        T.Check(model.StatusText == Strings.Get("Status.Finished") && model.StatusNote == "");
        window.Close();
    }
}
