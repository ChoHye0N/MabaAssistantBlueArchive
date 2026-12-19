// SPDX-License-Identifier: AGPL-3.0-only
// SPDX-FileCopyrightText: 2026 MabaAssistantBlueArchive contributors
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace Maba.Gui.Views;

// The mark "i" beside a label: an explanation of more than one line, shown while the pointer is on the
// mark or the keyboard is. Without a text the mark is not there.
//
// `Text` can also be set on a field with a header (Maba.Field): its style draws the mark after the label.
// The mark stays usable while the settings around it are locked: reading is not changing.
public sealed class InfoMark : Control
{
    public static readonly DependencyProperty TextProperty = DependencyProperty.RegisterAttached(
        "Text", typeof(string), typeof(InfoMark),
        new FrameworkPropertyMetadata("", (o, _) => (o as InfoMark)?.Show()));

    // The label the mark belongs to; a screen reader names the mark by it.
    public static readonly DependencyProperty AboutProperty = DependencyProperty.Register(
        nameof(About), typeof(string), typeof(InfoMark),
        new FrameworkPropertyMetadata("", (o, _) => ((InfoMark)o).Show()));

    public static string GetText(DependencyObject element) => (string)element.GetValue(TextProperty);
    public static void SetText(DependencyObject element, string value) => element.SetValue(TextProperty, value);

    // Wide enough for the longest line in both languages.
    private readonly TextBlock _text = new()
    {
        TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Left, LineHeight = 20, MaxWidth = 460,
    };
    private readonly ToolTip _tip;

    static InfoMark()
    {
        DefaultStyleKeyProperty.OverrideMetadata(typeof(InfoMark), new FrameworkPropertyMetadata(typeof(InfoMark)));
        // Not switched off together with what it stands in.
        IsEnabledProperty.OverrideMetadata(typeof(InfoMark), new UIPropertyMetadata(true, null, (_, own) => own));
    }

    public InfoMark()
    {
        // Over the mark: the label, the field and the pointer do not cover it and it covers neither.
        // The library's tool tip is 260 px wide at most, which would break the lines again.
        _tip = new ToolTip
        {
            Content = _text, MaxWidth = double.PositiveInfinity,
            Placement = PlacementMode.Top, PlacementTarget = this, VerticalOffset = -4,
        };
        ToolTip = _tip;
        ToolTipService.SetInitialShowDelay(this, 150);
        ToolTipService.SetShowDuration(this, int.MaxValue);
        Show();
    }

    public string Text
    {
        get => GetText(this);
        set => SetText(this, value);
    }

    public string About
    {
        get => (string)GetValue(AboutProperty);
        set => SetValue(AboutProperty, value);
    }

    private void Show()
    {
        _text.Text = Text;
        Visibility = string.IsNullOrEmpty(Text) ? Visibility.Collapsed : Visibility.Visible;
        AutomationProperties.SetName(this, Strings.Format("Settings.AboutField", About ?? ""));
        AutomationProperties.SetHelpText(this, Text ?? "");
    }

    // WPF takes a tool tip away on a click. Who clicks the mark wants to read it: it comes back and goes
    // when the pointer or the keyboard leaves.
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        _tip.IsOpen = true;
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        _tip.IsOpen = false;
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new FrameworkElementAutomationPeer(this);
}
