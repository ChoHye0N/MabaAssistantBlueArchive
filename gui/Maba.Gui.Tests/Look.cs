// SPDX-License-Identifier: AGPL-3.0-only
// SPDX-FileCopyrightText: 2026 MabaAssistantBlueArchive contributors
using System.Windows;
using System.Windows.Documents;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Maba.Gui.Tests;

// Looking at a view that is laid out without a window.
internal static class Look
{
    // Every element of the type under a root, in the order of the tree.
    public static IEnumerable<T> All<T>(DependencyObject root) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); ++i)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T hit) yield return hit;
            foreach (var deeper in All<T>(child)) yield return deeper;
        }
    }

    // Every element of the type under a root in the logical tree: what a window holds before it is shown.
    public static IEnumerable<T> Held<T>(DependencyObject root) where T : DependencyObject
    {
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
        {
            if (child is T hit) yield return hit;
            foreach (var deeper in Held<T>(child)) yield return deeper;
        }
    }

    // Lets the bindings of a window that is not shown take their values: they are queued, not set at once.
    public static void Settle() =>
        System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ContextIdle);

    // Drawn: it has a size and neither it nor anything it stands in is hidden. Without a window
    // `IsVisible` is always false, and an element under a collapsed parent keeps its last size.
    public static bool Drawn(FrameworkElement? element)
    {
        if (element is not { ActualWidth: > 0, ActualHeight: > 0 }) return false;
        for (DependencyObject? at = element; at is not null; at = VisualTreeHelper.GetParent(at))
            if (at is UIElement { Visibility: not Visibility.Visible }) return false;
        return true;
    }

    // Lays a view out at a width, as tall as it wants to be.
    public static void Lay(FrameworkElement view, double width)
    {
        view.Measure(new Size(width, double.PositiveInfinity));
        view.Arrange(new Rect(0, 0, width, view.DesiredSize.Height));
        view.UpdateLayout();
    }

    // Where an element stands in a view.
    public static Rect Box(FrameworkElement element, FrameworkElement view) =>
        new(element.TranslatePoint(new Point(0, 0), view), new Size(element.ActualWidth, element.ActualHeight));

    // Something under the element is painted in exactly this colour: the ground of a border or the
    // fill of a shape.
    public static bool Paints(FrameworkElement element, Color colour)
    {
        bool Is(Brush? brush) => brush is SolidColorBrush solid && solid.Color == colour;
        return All<Border>(element).Any(b => Is(b.Background)) || All<Shape>(element).Any(s => Is(s.Fill))
            || (element is Border self && Is(self.Background));
    }

    // The whole text of a text block, also when it is made of several runs.
    public static string Says(TextBlock block) => new TextRange(block.ContentStart, block.ContentEnd).Text;
}
