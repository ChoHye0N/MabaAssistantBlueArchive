// SPDX-License-Identifier: AGPL-3.0-only
// SPDX-FileCopyrightText: 2026 MabaAssistantBlueArchive contributors
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Threading;
using Maba.Gui.Services;
using Maba.Gui.ViewModels;
using Maba.Gui.Views;

namespace Maba.Gui.Tests;

// The window frame: tabs, the four screens, and where the settings live.
public static class FrameTests
{
    [TestCase]
    public static void TheSettingsFolderCanBeReplaced()
    {
        // Host points it at a folder of this test run, so no test reads or writes the player's settings.
        var folder = Environment.GetEnvironmentVariable("MABA_SETTINGS_DIR");
        T.Check(!string.IsNullOrEmpty(folder));
        T.Check(SettingsStore.FilePath == Path.Combine(folder ?? "", "settings.json"));
        var before = Environment.GetEnvironmentVariable("MABA_SETTINGS_DIR");
        try
        {
            Environment.SetEnvironmentVariable("MABA_SETTINGS_DIR", null);
            T.Check(SettingsStore.FilePath == Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MabaAssistantBlueArchive", "settings.json"));
        }
        finally
        {
            Environment.SetEnvironmentVariable("MABA_SETTINGS_DIR", before);
        }
    }

    [TestCase]
    public static void ATabIsChosenByItsName()
    {
        var tab = new TabConverter();
        T.Check(tab.Convert("log", typeof(bool?), "log", CultureInfo.InvariantCulture) is true);
        T.Check(tab.Convert("log", typeof(bool?), "tasks", CultureInfo.InvariantCulture) is false);
        T.Check(tab.Convert("log", typeof(Visibility), "log", CultureInfo.InvariantCulture) is Visibility.Visible);
        T.Check(tab.Convert("log", typeof(Visibility), "tasks", CultureInfo.InvariantCulture) is Visibility.Collapsed);
        // A tab that is chosen sets the name; one that loses the choice changes nothing.
        T.Check(tab.ConvertBack(true, typeof(string), "settings", CultureInfo.InvariantCulture) is "settings");
        T.Check(tab.ConvertBack(false, typeof(string), "settings", CultureInfo.InvariantCulture) == Binding.DoNothing);
    }

    // The UI library's stock controls bring their own focus mark or none; the window gives each the ring.
    [TestCase]
    public static void AControlThatTakesTheKeyboardGetsTheRing()
    {
        var app = Host.App();
        var ring = app.FindResource("Maba.Focus") as Style;
        var box = new System.Windows.Controls.TextBox();
        var panel = new System.Windows.Controls.StackPanel();
        panel.Children.Add(box);
        T.Check(box.FocusVisualStyle != ring);
        FocusRing.Attach(panel);
        box.RaiseEvent(new System.Windows.Input.KeyboardFocusChangedEventArgs(
            System.Windows.Input.Keyboard.PrimaryDevice, 0, null, box)
        { RoutedEvent = System.Windows.Input.Keyboard.PreviewGotKeyboardFocusEvent });
        T.Check(ring != null && box.FocusVisualStyle == ring);
    }

    // A ring with the large radius around a small box would be a circle; small controls get the small one.
    [TestCase]
    public static void ASmallControlGetsTheSmallRing()
    {
        var app = Host.App();
        var small = app.TryFindResource("Maba.Focus.Small") as Style;
        // A segment of a segmented bar: one of the program's own shapes, lower than a button.
        var box = ControlStyleTests.Make<System.Windows.Controls.RadioButton>("Maba.Segment");
        box.Content = "1";
        box.Measure(new Size(200, 200));
        box.Arrange(new Rect(0, 0, box.DesiredSize.Width, box.DesiredSize.Height));
        T.Check(box.ActualHeight is > 0 and < 30);
        T.Check(small != null && FocusRing.StyleFor(box) == small);
        var button = ControlStyleTests.Stock<System.Windows.Controls.Button>();
        button.Content = "1";
        button.Measure(new Size(200, 200));
        button.Arrange(new Rect(0, 0, button.DesiredSize.Width, button.DesiredSize.Height));
        T.Check(FocusRing.StyleFor(button) == app.FindResource("Maba.Focus"));
    }

    // A list cuts off what its rows draw outside their own bounds, so the ring of a row is inside them.
    [TestCase]
    public static void AListRowGetsItsRingInside()
    {
        var app = Host.App();
        var inside = app.TryFindResource("Maba.Focus.Inside") as Style;
        var template = inside?.Setters.OfType<Setter>().FirstOrDefault()?.Value as System.Windows.Controls.ControlTemplate;
        var ring = template?.LoadContent() as FrameworkElement;
        T.Check(ring != null && ring.Margin.Left >= 0 && ring.Margin.Top >= 0);
        T.Check(inside != null && FocusRing.StyleFor(new System.Windows.Controls.ListBoxItem()) == inside);
        T.Check(inside != null && FocusRing.StyleFor(new System.Windows.Controls.ComboBoxItem()) == inside);
    }

    // A number field takes the keyboard itself, so it gets the ordinary ring around the whole field.
    [TestCase]
    public static void TheRingOfANumberFieldGoesAroundTheWholeField()
    {
        var app = Host.App();
        var field = ControlStyleTests.Stock<Wpf.Ui.Controls.NumberBox>();
        field.Measure(new Size(400, 200));
        field.Arrange(new Rect(0, 0, 120, field.DesiredSize.Height));
        field.UpdateLayout();
        T.Check(field.ActualHeight >= 30 && field.Focusable);
        T.Check(ReferenceEquals(FocusRing.StyleFor(field), app.FindResource("Maba.Focus")));
    }

    // In a drop-down that takes typing the keyboard goes to the text box inside; the ring belongs
    // around the whole control.
    [TestCase]
    public static void TheRingOfADropDownThatTakesTypingGoesAroundTheWholeControl()
    {
        Host.App();
        var field = ControlStyleTests.Stock<System.Windows.Controls.ComboBox>();
        field.IsEditable = true;
        field.Width = 160;
        field.Measure(new Size(400, 200));
        field.Arrange(new Rect(0, 0, 160, field.DesiredSize.Height));
        field.UpdateLayout();
        var inner = VisualSearch.FindChild<System.Windows.Controls.TextBox>(field);
        T.Check(inner != null && inner.ActualWidth > 0 && inner.ActualWidth < field.ActualWidth);
        if (inner == null) return;
        var template = (FocusRing.StyleFor(inner)?.Setters.OfType<Setter>().FirstOrDefault()?.Value as System.Windows.Controls.ControlTemplate);
        var ring = template?.LoadContent() as FrameworkElement;
        T.Check(ring != null);
        if (ring == null) return;
        var origin = inner.TranslatePoint(new Point(0, 0), field);
        // Four pixels outside the control on every side, measured from the inner box.
        T.Check(Math.Abs(-ring.Margin.Left - (origin.X + 4)) < 0.01);
        T.Check(Math.Abs(-ring.Margin.Right - (field.ActualWidth - origin.X - inner.ActualWidth + 4)) < 0.01);
        T.Check(-ring.Margin.Right > 4);
    }

    // The library's controls bring a focus mark of their own; once one takes the keyboard it wears ours.
    [TestCase]
    public static void AStockControlShowsOnlyOurRing()
    {
        var app = Host.App();
        var ours = new[] { "Maba.Focus", "Maba.Focus.Small", "Maba.Focus.Inside" }.Select(k => app.FindResource(k)).ToList();
        var panel = new System.Windows.Controls.StackPanel();
        FocusRing.Attach(panel);
        var controls = new System.Windows.Controls.Control[]
        {
            ControlStyleTests.Stock<System.Windows.Controls.Button>(), ControlStyleTests.Stock<System.Windows.Controls.CheckBox>(),
            ControlStyleTests.Stock<System.Windows.Controls.ComboBox>(), ControlStyleTests.Stock<Wpf.Ui.Controls.TextBox>(),
            ControlStyleTests.Stock<Wpf.Ui.Controls.NumberBox>(), ControlStyleTests.Stock<System.Windows.Controls.Primitives.ToggleButton>(),
        };
        foreach (var control in controls)
        {
            panel.Children.Add(control);
            T.Check(!ours.Contains(control.FocusVisualStyle));
            control.RaiseEvent(new System.Windows.Input.KeyboardFocusChangedEventArgs(
                System.Windows.Input.Keyboard.PrimaryDevice, 0, null, control)
            { RoutedEvent = System.Windows.Input.Keyboard.PreviewGotKeyboardFocusEvent });
            T.Check(ours.Contains(control.FocusVisualStyle));
        }
    }

    // The tests borrow the program's Application object for its resources. Letting queued work run (as
    // Look.Settle does) must not start the program itself: no window of its own, no update check.
    [TestCase]
    public static void LettingQueuedWorkRunDoesNotStartTheProgram()
    {
        var app = Host.App();
        Look.Settle();
        T.Check(app.Windows.OfType<Window>().All(w => !w.IsVisible));
        T.Check(!Host.Started);
    }

    private static MainViewModel Model() =>
        new(new AppSettings(), new SettingsStore(), Dispatcher.CurrentDispatcher, null);

    [TestCase]
    public static void TheWindowOpensOnTheTasksTabAndNamesItsThemes()
    {
        Host.App();
        using var model = Model();
        T.Check(model.SelectedTab == "tasks");
        T.Check(model.ThemeChoices.Select(c => c.Value).SequenceEqual(new[] { "system", "light", "dark" }));
        // A label that equals its key means the string is missing.
        T.Check(model.ThemeChoices.All(c => c.Label.Length > 0 && !c.Label.StartsWith("Theme.", StringComparison.Ordinal)));
        T.Check(Strings.Find("Settings.Theme") != null && Strings.Find("Header.ProfileActions") != null);
    }

    // The theme is chosen on the settings screen and nowhere else.
    [TestCase]
    public static void TheHeaderHasNoThemeButton()
    {
        Host.App();
        using var model = Model();
        var window = new MainWindow { DataContext = model };
        try
        {
            T.Check(window.FindName("ProfileActions") != null && window.FindName("ThemeButton") == null);
            T.Check(Strings.Find("Header.Theme") == null);
            T.Check(Look.Held<System.Windows.Controls.ComboBox>(window)
                        .Count(c => System.Windows.Automation.AutomationProperties.GetName(c) == Strings.Get("Settings.Theme")) == 1);
        }
        finally
        {
            window.Close();
        }
    }

    private static Color Token(string key) => ((SolidColorBrush)Application.Current.FindResource(key)).Color;

    // The frame, the caption buttons and the title come from the UI library; the ground stays ours in
    // both themes, also when the theme changes while the window exists.
    [TestCase]
    public static void TheWindowIsTheLibrarysWithOurGround()
    {
        Host.App();
        using var model = Model();
        using var theme = new ThemeService(() => false);
        var window = new MainWindow { DataContext = model };
        try
        {
            T.Check((Window)window is Wpf.Ui.Controls.FluentWindow
            {
                ExtendsContentIntoTitleBar: true, WindowBackdropType: Wpf.Ui.Controls.WindowBackdropType.None,
            });
            Look.Settle();
            var bars = Look.Held<Wpf.Ui.Controls.TitleBar>(window).ToList();
            T.Check(bars.Count == 1 && bars[0].Title == model.WindowTitle && model.WindowTitle.Length > 0 && bars[0].Icon != null);
            T.Check(window.UseLayoutRounding);
            foreach (var dark in new[] { false, true })
            {
                theme.Apply(dark);
                // The library sets the window's own ground to its application colour; ours is painted by the content.
                T.Check(((window.Content as System.Windows.Controls.Panel)?.Background as SolidColorBrush)?.Color == Token("Maba.Bg"));
            }
        }
        finally
        {
            window.Close();
        }
    }

    // The icon exists only while the notification setting is on: with the setting off the program has
    // no entry in the tray at all.
    [TestCase]
    public static void TheTrayIconFollowsTheNotificationSetting()
    {
        Host.App();
        using var model = Model();
        model.NotifyOnFinish = false;
        var window = new MainWindow { DataContext = model };
        try
        {
            T.Check(window.TrayIcon == null);
            model.NotifyOnFinish = true;
            var icon = window.TrayIcon;
            T.Check(icon is { ToolTipText: "MABA", IconSource: not null, IsDisposed: false });
            // Nothing is put into the tray before the window is shown.
            T.Check(icon is { IsCreated: false });
            model.NotifyOnFinish = false;
            T.Check(window.TrayIcon == null && icon is { IsDisposed: true });
        }
        finally
        {
            window.Close();
        }
    }

    // An icon that is not removed stays in the tray until the pointer passes over it.
    [TestCase]
    public static void ClosingTheWindowRemovesTheTrayIcon()
    {
        Host.App();
        using var model = Model();
        model.NotifyOnFinish = true;
        var window = new MainWindow { DataContext = model };
        var icon = window.TrayIcon;
        T.Check(icon is { IsDisposed: false });
        window.Close();
        T.Check(icon is { IsDisposed: true } && window.TrayIcon == null);
    }

    [TestCase]
    public static void AFailedRunNotifiesAsAWarning()
    {
        T.Check(MainWindow.NoticeIcon(failed: true) == H.NotifyIcon.Core.NotificationIcon.Warning);
        T.Check(MainWindow.NoticeIcon(failed: false) == H.NotifyIcon.Core.NotificationIcon.Info);
    }

    // The two dialogs wear the same frame, without the buttons a dialog has no use for.
    [TestCase]
    public static void TheDialogsWearTheSameFrame()
    {
        Host.App();
        foreach (var dialog in new Window[] { ConfirmDialog.Build("title", "text", "yes", "no"), UpdateNotesDialog.Build(new ReleaseNotesInfo("1.0.0", "", []), "") })
        {
            T.Check(dialog is Wpf.Ui.Controls.FluentWindow { ExtendsContentIntoTitleBar: true, WindowBackdropType: Wpf.Ui.Controls.WindowBackdropType.None });
            Look.Settle();
            var bars = Look.Held<Wpf.Ui.Controls.TitleBar>(dialog).ToList();
            T.Check(bars.Count == 1 && bars[0] is { ShowMinimize: false, ShowMaximize: false } && bars[0].Title == dialog.Title && dialog.Title.Length > 0);
            T.Check(dialog.UseLayoutRounding);
            T.Check(((dialog.Content as System.Windows.Controls.Panel)?.Background as SolidColorBrush)?.Color == Token("Maba.Panel"));
            // The library's window style has a smallest size made for a main window.
            T.Check(dialog.MinWidth == 0 && dialog.MinHeight == 0);
            dialog.Close();
        }
    }

    // The mark beside a question is the program's own drawing. A key that no dictionary holds gives no
    // error: the space just stays empty.
    [TestCase]
    public static void AQuestionShowsItsMark()
    {
        Host.App();
        var dialog = ConfirmDialog.Build("title", "text", "yes", "no");
        Look.Settle();
        T.Check(dialog.AskMark.Data is { } mark && !mark.Bounds.IsEmpty);
        dialog.Close();
    }

    private static bool Finishes(MainViewModel model)
    {
        try
        {
            model.OnCoreEvent(Make.Json("""{"type":"run","status":"finished","ok":true,"cancelled":false,"error":""}"""));
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    // The notification is a courtesy at the end of a run, not a part of it: when showing it fails, the
    // rest of the run's end (the mark of a scheduled day, what follows a run) still happens, and the
    // log says why nothing was shown.
    [TestCase]
    public static void ANoticeThatFailsDoesNotStopTheEndOfARun()
    {
        Host.App();
        using var model = Model();
        model.NotifyOnFinish = true;
        model.RunNotice += (_, _, _) => throw new InvalidOperationException("the tray said no");
        var before = model.Log.Count;
        T.Check(Finishes(model));
        T.Check(model.Log.Skip(before).Any(line => line.Level == "warn" && line.Message.Contains("the tray said no")));
    }

    // The same with the window's own notification and an icon the tray never took.
    [TestCase]
    public static void ANoticeWithoutAnIconInTheTrayEndsTheRunAllTheSame()
    {
        Host.App();
        using var model = Model();
        model.NotifyOnFinish = true;
        var window = new MainWindow { DataContext = model };
        try
        {
            T.Check(window.TrayIcon is { IsCreated: false });
            T.Check(Finishes(model));
        }
        finally
        {
            window.Close();
        }
    }

    // The tray can refuse an icon (the shell is restarting or does not answer): the window opens
    // without one.
    [TestCase]
    public static void ARefusedTrayCallIsNotAnError()
    {
        T.Check(!MainWindow.Tray(() => throw new InvalidOperationException("TryCreate failed.")));
        T.Check(!MainWindow.Tray(() => throw new ObjectDisposedException("icon")));
        T.Check(MainWindow.Tray(() => { }));
    }

    // Loading a screen resolves its static resources, and a layout pass builds its templates: a key
    // that does not exist throws in one of the two.
    private static bool Lays(FrameworkElement view, MainViewModel model, double width, double height)
    {
        view.DataContext = model;
        view.Measure(new Size(width, height));
        view.Arrange(new Rect(0, 0, width, height));
        view.UpdateLayout();
        return view.ActualWidth > 0 && view.ActualHeight > 0;
    }

    [TestCase]
    public static void EveryScreenLoadsAtTheSmallestWindow()
    {
        Host.App();
        using var model = Model();
        T.Check(Lays(new TasksView(), model, 936, 480));
        T.Check(Lays(new CalendarView(), model, 936, 480));
        T.Check(Lays(new AccountView(), model, 936, 480));
        T.Check(Lays(new SettingsView(), model, 936, 480));
        T.Check(Lays(new LogView(), model, 936, 480));
    }

    // A line of the log: the time muted, the level in the accent colour, the message in the ordinary ink.
    [TestCase]
    public static void ALogLineShowsTimeLevelAndMessage()
    {
        var app = Host.App();
        using var model = Model();
        model.Log.Add(new LogEntry(new DateTime(2026, 12, 18, 9, 5, 7), "info", "hello"));
        var view = new LogView();
        T.Check(Lays(view, model, 936, 480));
        var line = VisualSearch.FindChild<System.Windows.Controls.ListBoxItem>(view) is { } row
            ? VisualSearch.FindChild<System.Windows.Controls.TextBlock>(row) : null;
        T.Check(line != null);
        if (line == null) return;
        // The line breaks between the three parts are runs of their own (a space each).
        var runs = line.Inlines.OfType<System.Windows.Documents.Run>().Where(r => r.Text.Trim().Length > 0).ToList();
        T.Check(runs.Count == 3 && runs[0].Text == "09:05:07" && runs[1].Text == "info" && runs[2].Text == "hello");
        if (runs.Count != 3) return;
        T.Check(runs[0].Foreground == app.FindResource("Maba.Muted"));
        T.Check(runs[1].Foreground == app.FindResource("Maba.Accent"));
    }

    // The log is read in bulk: a line takes the height of its text and little more.
    [TestCase]
    public static void ALogLineIsAsHighAsItsText()
    {
        Host.App();
        using var model = Model();
        model.Log.Add(new LogEntry(new DateTime(2026, 12, 18, 9, 5, 7), "info", "hello"));
        model.Log.Add(new LogEntry(new DateTime(2026, 12, 18, 9, 5, 8), "warn", "again"));
        var view = new LogView();
        T.Check(Lays(view, model, 936, 480));
        var rows = Look.All<System.Windows.Controls.ListBoxItem>(view).ToList();
        T.Check(rows.Count == 2);
        if (rows.Count != 2) return;
        var text = VisualSearch.FindChild<System.Windows.Controls.TextBlock>(rows[0])!;
        T.Check(rows[0].ActualHeight <= text.ActualHeight + 6);
        // The second line starts right under the first.
        T.Check(rows[1].TranslatePoint(new Point(0, 0), view).Y - rows[0].TranslatePoint(new Point(0, 0), view).Y <= text.ActualHeight + 6);
    }
}
