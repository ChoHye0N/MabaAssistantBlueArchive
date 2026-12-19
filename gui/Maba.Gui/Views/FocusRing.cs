// SPDX-License-Identifier: AGPL-3.0-only
// SPDX-FileCopyrightText: 2026 MabaAssistantBlueArchive contributors
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Shapes;

namespace Maba.Gui.Views;

// Keyboard focus looks the same on every control (docs/notes/gui-redesign.md, 4.3): a 2 px accent ring
// with a 2 px gap. The program's own styles name the ring themselves; the UI library's stock controls
// bring another mark or none, so whatever is about to take the keyboard inside the given root is handed
// the ring first.
internal static class FocusRing
{
    private const double Gap = 4;          // from the control's edge to the outside of the ring
    private const double SmallBelow = 30;  // a lower control gets the small radius, or the ring is a circle

    public static void Attach(UIElement root) =>
        root.AddHandler(Keyboard.PreviewGotKeyboardFocusEvent, new KeyboardFocusChangedEventHandler(OnFocus), handledEventsToo: true);

    private static void OnFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (e.NewFocus is FrameworkElement element)
        {
            if (StyleFor(element) is { } ring && !ReferenceEquals(element.FocusVisualStyle, ring)) element.FocusVisualStyle = ring;
        }
        else if (e.NewFocus is FrameworkContentElement content)
        {
            // A link inside a line of text.
            if (Application.Current?.TryFindResource("Maba.Focus.Small") is Style ring && !ReferenceEquals(content.FocusVisualStyle, ring))
                content.FocusVisualStyle = ring;
        }
    }

    internal static Style? StyleFor(FrameworkElement element)
    {
        // The text box inside a drop-down that takes typing has the keyboard for the whole control: the
        // ring goes around the control.
        if (element is TextBoxBase && element.TemplatedParent is Control field && field.ActualWidth > 0) return Around(element, field);
        var key = element is ListBoxItem ? "Maba.Focus.Inside"   // the list cuts off a ring outside the row
            : element.ActualHeight > 0 && element.ActualHeight < SmallBelow ? "Maba.Focus.Small"
            : "Maba.Focus";
        return Application.Current?.TryFindResource(key) as Style;
    }

    // WPF draws the focus mark over the focused element itself, so the ring of an inner part is the
    // ordinary one with its margins moved out to the edges of the control around it.
    private static Style Around(FrameworkElement inner, FrameworkElement outer)
    {
        var origin = inner.TranslatePoint(new Point(0, 0), outer);
        var margin = new Thickness(
            -(origin.X + Gap), -(origin.Y + Gap),
            -(outer.ActualWidth - origin.X - inner.ActualWidth + Gap),
            -(outer.ActualHeight - origin.Y - inner.ActualHeight + Gap));
        var radius = outer.ActualHeight < SmallBelow ? 5.0 : 7.0;
        var ring = new FrameworkElementFactory(typeof(Rectangle));
        ring.SetValue(FrameworkElement.MarginProperty, margin);
        ring.SetValue(Rectangle.RadiusXProperty, radius);
        ring.SetValue(Rectangle.RadiusYProperty, radius);
        ring.SetValue(Shape.StrokeThicknessProperty, 2.0);
        ring.SetResourceReference(Shape.StrokeProperty, "Maba.Accent");
        var template = new ControlTemplate(typeof(Control)) { VisualTree = ring };
        template.Seal();
        var style = new Style(typeof(Control));
        style.Setters.Add(new Setter(Control.TemplateProperty, template));
        style.Seal();
        return style;
    }
}
