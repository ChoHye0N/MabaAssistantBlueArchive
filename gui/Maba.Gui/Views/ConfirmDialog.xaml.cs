// SPDX-License-Identifier: AGPL-3.0-only
// SPDX-FileCopyrightText: 2026 MabaAssistantBlueArchive contributors
using System.Windows;

namespace Maba.Gui.Views;

// A question in the window's own style. The library's message box plays a system sound on opening.
public partial class ConfirmDialog
{
    private ConfirmDialog(string title, string message, string confirm, string cancel)
    {
        InitializeComponent();
        FocusRing.Attach(this);
        Title = title;
        MessageText.Text = message;
        ConfirmButton.Content = confirm;
        CancelButton.Content = cancel;
        Loaded += (_, _) => CancelButton.Focus();
    }

    // Not shown yet and without an owner.
    internal static ConfirmDialog Build(string title, string message, string confirm, string cancel) =>
        new(title, message, confirm, cancel);

    public static bool Ask(string title, string message, string confirm, string cancel)
    {
        var dialog = Build(title, message, confirm, cancel);
        dialog.Owner = Application.Current.MainWindow;
        return dialog.ShowDialog() == true;
    }

    private void OnConfirm(object sender, RoutedEventArgs e) => DialogResult = true;
}
