// SPDX-License-Identifier: AGPL-3.0-only
// SPDX-FileCopyrightText: 2026 MabaAssistantBlueArchive contributors
using System.Windows;
using System.Windows.Controls;

namespace Maba.Gui.Views;

// A label with a note: the note stands beside the label, smaller and paler, in place of text in
// parentheses. Where the two do not fit in one line the note moves under the label as a whole.
//
// `Note` can also be set on a control (a check box, a field with a header): its style draws the
// control's own text with this panel, so the text stays the control's name for a screen reader.
public sealed class NotedText : WrapPanel
{
    public static readonly DependencyProperty LabelProperty = DependencyProperty.Register(
        nameof(Label), typeof(string), typeof(NotedText),
        new FrameworkPropertyMetadata("", (o, e) => ((NotedText)o)._label.Text = e.NewValue as string ?? ""));

    public static readonly DependencyProperty NoteProperty = DependencyProperty.RegisterAttached(
        "Note", typeof(string), typeof(NotedText),
        new FrameworkPropertyMetadata("", (o, e) => (o as NotedText)?.ShowNote(e.NewValue as string ?? "")));

    public static string GetNote(DependencyObject element) => (string)element.GetValue(NoteProperty);
    public static void SetNote(DependencyObject element, string value) => element.SetValue(NoteProperty, value);

    private readonly TextBlock _label = new()
    {
        TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Bottom,
    };
    private readonly TextBlock _note = new()
    {
        TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 1),
        Visibility = Visibility.Collapsed,
    };

    public NotedText()
    {
        _note.SetResourceReference(TextBlock.FontSizeProperty, "Maba.Size.Caption");
        _note.SetResourceReference(TextBlock.ForegroundProperty, "Maba.Muted");
        _note.SetResourceReference(TextBlock.FontWeightProperty, "Maba.Weight.Body");
        Children.Add(_label);
        Children.Add(_note);
        // The text of a locked check box turns grey; the note has a colour of its own and fades with it.
        IsEnabledChanged += (_, _) => _note.Opacity = IsEnabled ? 1 : 0.5;
    }

    public string Label
    {
        get => (string)GetValue(LabelProperty);
        set => SetValue(LabelProperty, value);
    }

    public string Note
    {
        get => GetNote(this);
        set => SetNote(this, value);
    }

    private void ShowNote(string note)
    {
        _note.Text = note;
        _note.Visibility = note.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        _label.Margin = new Thickness(0, 0, note.Length > 0 ? 8 : 0, 0);
    }
}
