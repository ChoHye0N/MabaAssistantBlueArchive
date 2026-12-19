// SPDX-License-Identifier: AGPL-3.0-only
// SPDX-FileCopyrightText: 2026 MabaAssistantBlueArchive contributors
using System.Windows;
using System.Windows.Controls;

namespace Maba.Gui.Views;

// Lays out the blocks of a task. Blocks that run in sequence stand side by side while each of them
// gets MinItemWidth; narrower than that, and for blocks that are no sequence, they stand one under
// the other.
public sealed class SequencePanel : Panel
{
    public static readonly DependencyProperty IsSequenceProperty = DependencyProperty.Register(
        nameof(IsSequence), typeof(bool), typeof(SequencePanel),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public static readonly DependencyProperty MinItemWidthProperty = DependencyProperty.Register(
        nameof(MinItemWidth), typeof(double), typeof(SequencePanel),
        new FrameworkPropertyMetadata(320.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public static readonly DependencyProperty GapProperty = DependencyProperty.Register(
        nameof(Gap), typeof(double), typeof(SequencePanel),
        new FrameworkPropertyMetadata(12.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

    // The blocks run in the order they stand: they may share a line.
    public bool IsSequence
    {
        get => (bool)GetValue(IsSequenceProperty);
        set => SetValue(IsSequenceProperty, value);
    }

    public double MinItemWidth
    {
        get => (double)GetValue(MinItemWidthProperty);
        set => SetValue(MinItemWidthProperty, value);
    }

    // The room between two blocks.
    public double Gap
    {
        get => (double)GetValue(GapProperty);
        set => SetValue(GapProperty, value);
    }

    // The blocks stand one under the other (as of the last layout).
    public bool IsStacked { get; private set; }

    protected override Size MeasureOverride(Size availableSize)
    {
        var count = InternalChildren.Count;
        if (count == 0) return default;
        var gaps = Gap * (count - 1);
        IsStacked = !IsSequence || availableSize.Width < count * MinItemWidth + gaps;
        double width = 0, height = 0;
        if (IsStacked)
        {
            foreach (UIElement child in InternalChildren)
            {
                child.Measure(new Size(availableSize.Width, double.PositiveInfinity));
                width = Math.Max(width, child.DesiredSize.Width);
                height += child.DesiredSize.Height;
            }
            return new Size(width, height + gaps);
        }
        var each = (availableSize.Width - gaps) / count;   // infinite when the room is: every block as wide as it likes
        foreach (UIElement child in InternalChildren)
        {
            child.Measure(new Size(each, double.PositiveInfinity));
            width = Math.Max(width, child.DesiredSize.Width);
            height = Math.Max(height, child.DesiredSize.Height);
        }
        return new Size(double.IsInfinity(each) ? width * count + gaps : availableSize.Width, height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var count = InternalChildren.Count;
        var each = count == 0 ? 0 : Math.Max(0, (finalSize.Width - Gap * (count - 1)) / count);
        double at = 0;
        foreach (UIElement child in InternalChildren)
        {
            // A block keeps its own height: one that is switched off is only its header.
            var slot = IsStacked
                ? new Rect(0, at, finalSize.Width, child.DesiredSize.Height)
                : new Rect(at, 0, each, child.DesiredSize.Height);
            child.Arrange(slot);
            at += (IsStacked ? slot.Height : slot.Width) + Gap;
        }
        return finalSize;
    }
}
