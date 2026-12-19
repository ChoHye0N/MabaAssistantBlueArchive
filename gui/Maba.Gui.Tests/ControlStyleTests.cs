// SPDX-License-Identifier: AGPL-3.0-only
// SPDX-FileCopyrightText: 2026 MabaAssistantBlueArchive contributors
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Shapes;
using Maba.Gui.Services;

namespace Maba.Gui.Tests;

// The styles of Themes/Controls.xaml and the UI library's stock controls, in the program's own resources.
public static class ControlStyleTests
{
    private static Color? Colour(string key) => (Application.Current.TryFindResource(key) as SolidColorBrush)?.Color;

    private static Color? Colour(Brush? brush) => (brush as SolidColorBrush)?.Color;

    internal static T Make<T>(string key) where T : FrameworkElement, new()
    {
        var element = new T { Style = (Style)Application.Current.FindResource(key) };
        (element as Control)?.ApplyTemplate();
        return element;
    }

    // A control made in code takes the style without a key only once it is initialised.
    internal static T Stock<T>() where T : FrameworkElement, new()
    {
        var element = new T();
        element.BeginInit();
        element.EndInit();
        return element;
    }

    // The style exists and an element that wears it builds its template (a missing resource throws there).
    private static bool Builds(string key)
    {
        if (Application.Current.TryFindResource(key) is not Style style || style.TargetType == null) return false;
        if (Activator.CreateInstance(style.TargetType) is not FrameworkElement element) return false;
        element.Style = style;
        if (element is not Control control) return true;
        control.ApplyTemplate();
        return VisualTreeHelper.GetChildrenCount(control) > 0;
    }

    [TestCase]
    public static void EveryStyleBuilds()
    {
        Host.App();
        T.Check(Builds("Maba.Focus"));
        T.Check(Builds("Maba.Card"));
        T.Check(Builds("Maba.Block"));
        T.Check(Builds("Maba.Button.Start"));
        T.Check(Builds("Maba.Switch"));
        T.Check(Builds("Maba.Segmented"));
        T.Check(Builds("Maba.Segment.Single"));
        T.Check(Builds("Maba.Segment.Multi"));
        T.Check(Builds("Maba.Tag"));
        T.Check(Builds("Maba.Badge.Number"));
        T.Check(Builds("Maba.HeaderTab"));
    }

    private static Rectangle? Ring(string key) =>
        ((Application.Current.FindResource(key) as Style)?.Setters.OfType<Setter>()
            .FirstOrDefault(x => x.Property == Control.TemplateProperty)?.Value as ControlTemplate)?.LoadContent() as Rectangle;

    private static Border? Part(Control control, string name) => control.Template.FindName(name, control) as Border;

    // One scale, the UI library's: 8 for a card, 4 for a control-sized shape, 2 for a part set inside one.
    [TestCase]
    public static void ShapesFollowTheScale()
    {
        Host.App();
        T.Check(Make<Border>("Maba.Card").CornerRadius == new CornerRadius(8));
        foreach (var key in new[] { "Maba.Block", "Maba.Segmented", "Maba.Badge.Number", "Maba.Tag" })
            T.Check(Make<Border>(key).CornerRadius == new CornerRadius(4));
        var toggle = Make<ToggleButton>("Maba.Switch");
        T.Check(Part(toggle, "Track")?.CornerRadius == new CornerRadius(4) && Part(toggle, "Knob")?.CornerRadius == new CornerRadius(2));
        foreach (var segment in new Control[] { Make<RadioButton>("Maba.Segment.Single"), Make<ToggleButton>("Maba.Segment.Multi") })
            T.Check(Part(segment, "Ground")?.CornerRadius == new CornerRadius(2) && Part(segment, "Outline")?.CornerRadius == new CornerRadius(2));
        // Every outline is 1 px.
        foreach (var key in new[] { "Maba.Card", "Maba.Block", "Maba.Segmented", "Maba.Badge.Number", "Maba.Tag" })
            T.Check(Make<Border>(key).BorderThickness == new Thickness(1));
        T.Check(toggle.BorderThickness == new Thickness(1) && Make<RadioButton>("Maba.Segment.Single").BorderThickness == new Thickness(1));
        // The focus ring follows its control: its line runs 3 px outside a shape of 4 (7) or of 2 (5),
        // and 1 px inside a row of 4 (3).
        T.Check(Ring("Maba.Focus")?.RadiusX == 7 && Ring("Maba.Focus.Small")?.RadiusX == 5 && Ring("Maba.Focus.Inside")?.RadiusX == 3);
        T.Check(new[] { "Maba.Focus", "Maba.Focus.Small", "Maba.Focus.Inside" }.All(k => Ring(k)?.StrokeThickness == 2));
    }

    // A shape that paints its ground and its outline with one element leaves a light seam between the
    // two. Here the ground is an element of its own, without an outline, exactly under the element that
    // draws the outline.
    private static bool FillReachesOutline(Control control, string outline)
    {
        Look.Lay(control, 120);
        var ground = Part(control, "Ground");
        var line = Part(control, outline);
        if (ground == null || line == null) return false;
        var same = ground.ActualWidth > 0 && ground.ActualWidth == line.ActualWidth && ground.ActualHeight == line.ActualHeight
                   && ground.TranslatePoint(new Point(0, 0), control) == line.TranslatePoint(new Point(0, 0), control);
        return same && ground.BorderThickness == new Thickness(0) && ground.Background != null
               && line.Background == null && line.BorderThickness == new Thickness(1) && ground.CornerRadius == line.CornerRadius;
    }

    [TestCase]
    public static void TheSwitchFillReachesItsOutline()
    {
        Host.App();
        var toggle = Make<ToggleButton>("Maba.Switch");
        T.Check(FillReachesOutline(toggle, "Track"));
        toggle.IsChecked = true;
        T.Check(FillReachesOutline(toggle, "Track"));
        T.Check(Colour(Part(toggle, "Ground")?.Background) != null && Colour(Part(toggle, "Ground")?.Background) == Colour("Maba.Accent"));
    }

    [TestCase]
    public static void AChosenSegmentIsFilledToItsOutline()
    {
        Host.App();
        var multi = Make<ToggleButton>("Maba.Segment.Multi");
        multi.Content = "1";
        T.Check(FillReachesOutline(multi, "Outline"));
        multi.IsChecked = true;
        T.Check(FillReachesOutline(multi, "Outline"));
        T.Check(Colour(Part(multi, "Ground")?.Background) != null && Colour(Part(multi, "Ground")?.Background) == Colour("Maba.Accent"));
        T.Check(Colour(Part(multi, "Outline")?.BorderBrush) == Colour("Maba.Accent"));
    }

    // Check boxes, drop-downs and fields come from the one UI library, and the program is built against
    // no other.
    [TestCase]
    public static void TheStockControlsAreTheLibrarys()
    {
        var app = Host.App();
        foreach (var control in new Control[] { Stock<CheckBox>(), Stock<ComboBox>(), Stock<Wpf.Ui.Controls.TextBox>(), Stock<Wpf.Ui.Controls.NumberBox>() })
        {
            control.ApplyTemplate();
            T.Check(VisualTreeHelper.GetChildrenCount(control) > 0);
            var style = control.Style ?? app.TryFindResource(control.GetType()) as Style;
            T.Check(FromTheLibrary(style) || FromTheLibrary(style?.BasedOn));
        }
        var library = typeof(Wpf.Ui.Markup.ControlsDictionary).Assembly;
        T.Check(app.Resources.MergedDictionaries.All(d => d.GetType() == typeof(ResourceDictionary) || d.GetType().Assembly == library));
        // What the program itself is built against, beside the framework: the UI library, the tray icon
        // and the MVVM helpers.
        var used = typeof(Maba.Gui.App).Assembly.GetReferencedAssemblies().Select(a => a.Name!)
            .Where(n => !n.StartsWith("System") && !n.StartsWith("Microsoft") && !n.StartsWith("Presentation")
                        && n is not ("WindowsBase" or "netstandard" or "mscorlib")).OrderBy(n => n, StringComparer.Ordinal).ToList();
        if (used.Count != 4) Console.WriteLine("  built against: " + string.Join(", ", used));
        T.Check(used.SequenceEqual(new[] { "CommunityToolkit.Mvvm", "H.NotifyIcon", "H.NotifyIcon.Wpf", "Wpf.Ui" }));
    }

    // The start button is the library's button in amber: at rest, under the pointer and pressed.
    [TestCase]
    public static void TheStartButtonIsAmberInEveryState()
    {
        Host.App();
        var start = Make<Wpf.Ui.Controls.Button>("Maba.Button.Start");
        T.Check(Colour(start.Background) != null && Colour(start.Background) == Colour("Maba.Amber"));
        T.Check(Colour(start.BorderBrush) == Colour("Maba.AmberLine"));
        T.Check(Colour(start.Foreground) != null && Colour(start.Foreground) == Colour("Maba.AmberInk"));
        T.Check(Colour(start.MouseOverBackground) != null && Colour(start.MouseOverBackground) == Colour("Maba.AmberOver"));
        T.Check(Colour(start.PressedBackground) != null && Colour(start.PressedBackground) == Colour("Maba.AmberDown"));
        T.Check(Colour(start.PressedForeground) == Colour("Maba.AmberInk"));
        start.Content = "x";
        Look.Lay(start, 120);
        T.Check(Look.Paints(start, Colour("Maba.Amber")!.Value));
    }

    // In the library's dictionaries, not in a dictionary of the program.
    private static bool FromTheLibrary(Style? style)
    {
        bool Holds(ResourceDictionary dictionary) =>
            dictionary.Values.OfType<Style>().Contains(style) || dictionary.MergedDictionaries.Any(Holds);
        return style != null && Application.Current.Resources.MergedDictionaries.OfType<Wpf.Ui.Markup.ControlsDictionary>().Any(Holds);
    }

    // Buttons and tabs are the library's: the program's styles for them set properties and nothing else.
    [TestCase]
    public static void NoButtonOrTabStyleBringsItsOwnTemplate()
    {
        var app = Host.App();
        foreach (var key in new[] { "Maba.Button.Start", "Maba.HeaderTab" })
        {
            var style = app.TryFindResource(key) as Style;
            T.Check(style != null && !style.Setters.OfType<Setter>().Any(s => s.Property == Control.TemplateProperty));
            T.Check(FromTheLibrary(style?.BasedOn));
        }
        // A button without a style of the program is the library's too.
        T.Check(FromTheLibrary(Stock<Button>().Style ?? app.TryFindResource(typeof(Button)) as Style));
        T.Check(FromTheLibrary(app.TryFindResource(typeof(ToggleButton)) as Style));
        foreach (var gone in new[] { "Maba.Button", "Maba.Button.Compact", "Maba.Button.Primary", "Maba.Button.Danger",
                                     "Maba.Button.Icon", "Maba.Button.Icon.Toggle", "Maba.Toggle" })
            T.Check(app.TryFindResource(gone) == null);
    }

    [TestCase]
    public static void TheSwitchShowsItsStateWithoutColourAlone()
    {
        Host.App();
        var toggle = Make<ToggleButton>("Maba.Switch");
        var track = toggle.Template.FindName("Track", toggle) as Border;
        var knob = toggle.Template.FindName("Knob", toggle) as Border;
        T.Check(track != null && knob != null);
        if (track == null || knob == null) return;
        T.Check(knob.HorizontalAlignment == HorizontalAlignment.Left);
        T.Check(Colour(track.BorderBrush) != null && Colour(track.BorderBrush) == Colour("Maba.Line2"));
        toggle.IsChecked = true;
        T.Check(knob.HorizontalAlignment == HorizontalAlignment.Right);      // position, not only colour
        T.Check(Colour(track.BorderBrush) != null && Colour(track.BorderBrush) == Colour("Maba.Accent"));
        T.Check(Colour(knob.Background) == Colour("Maba.AccentInk"));
    }

    [TestCase]
    public static void AChosenSegmentStandsOut()
    {
        Host.App();
        var single = Make<RadioButton>("Maba.Segment.Single");
        var body = single.FontWeight;
        T.Check(Colour(single.Foreground) != null && Colour(single.Foreground) == Colour("Maba.Muted"));
        single.IsChecked = true;
        T.Check(Colour(single.BorderBrush) != null && Colour(single.BorderBrush) == Colour("Maba.Accent"));
        T.Check(Colour(single.Foreground) == Colour("Maba.Ink") && single.FontWeight != body);
        var multi = Make<ToggleButton>("Maba.Segment.Multi");
        multi.IsChecked = true;
        T.Check(Colour(multi.Background) != null && Colour(multi.Background) == Colour("Maba.Accent"));
        T.Check(Colour(multi.Foreground) == Colour("Maba.AccentInk"));
    }

    // The chosen tab is filled with the accent of the theme in use and has the stronger weight; the
    // others have no fill.
    [TestCase]
    public static void AChosenTabStandsOut()
    {
        Host.App();
        using var service = new ThemeService(() => false);
        foreach (var dark in new[] { true, false })
        {
            service.Apply(dark);
            var accent = Colour("Maba.Accent")!.Value;
            var tab = Make<RadioButton>("Maba.HeaderTab");
            tab.Content = "x";
            Look.Lay(tab, 100);
            var body = tab.FontWeight;
            T.Check(!Look.Paints(tab, accent));
            tab.IsChecked = true;
            Look.Lay(tab, 100);
            T.Check(Look.Paints(tab, accent) && tab.FontWeight != body);
        }
    }

    [TestCase]
    public static void EveryControlStyleHasTheFocusRing()
    {
        var app = Host.App();
        var ring = app.TryFindResource("Maba.Focus") as Style;
        T.Check(ring != null);
        T.Check(Make<ToggleButton>("Maba.Switch").FocusVisualStyle == ring);
        T.Check(Make<RadioButton>("Maba.Segment.Single").FocusVisualStyle == ring);
        T.Check(Make<ToggleButton>("Maba.Segment.Multi").FocusVisualStyle == ring);
        T.Check(Make<RadioButton>("Maba.HeaderTab").FocusVisualStyle == ring);
    }
}
