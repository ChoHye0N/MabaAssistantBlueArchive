// SPDX-License-Identifier: AGPL-3.0-only
// SPDX-FileCopyrightText: 2026 MabaAssistantBlueArchive contributors
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Maba.Gui.ViewModels;

namespace Maba.Gui.Views;

public partial class CalendarView : UserControl
{
    public CalendarView() => InitializeComponent();

    private CalendarViewModel? Calendar => Root.DataContext as CalendarViewModel;

    // The readout line follows the pointer over the bars; the keyboard moves the chosen day itself.
    private void OnBarEnter(object sender, MouseEventArgs e)
    {
        if (Calendar is { } calendar && sender is FrameworkElement { DataContext: ChartBar bar }) calendar.HoverCell = bar.Cell;
    }

    private void OnBarLeave(object sender, MouseEventArgs e)
    {
        if (Calendar is { } calendar) calendar.HoverCell = null;
    }

    // The item a list hands the keyboard focus to when the focus comes in from outside: the chosen
    // day's, when it can take the focus. Null: the list is entered as the framework does it.
    internal static ListBoxItem? EntryItem(ListBox list) =>
        list.SelectedItem is { } chosen
        && list.ItemContainerGenerator.ContainerFromItem(chosen) is ListBoxItem { IsEnabled: true, Visibility: Visibility.Visible } item
            ? item
            : null;

    // Tab into a list lands on the chosen day, so the arrow keys go on from there. By keyboard only:
    // a click chooses the item it hits.
    private void OnListGotFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (sender is not ListBox list || InputManager.Current.MostRecentInputDevice is not KeyboardDevice) return;
        if (e.OldFocus is Visual old && old.IsDescendantOf(list)) return;
        if (EntryItem(list) is { } item && !ReferenceEquals(item, e.NewFocus)) item.Focus();
    }
}
