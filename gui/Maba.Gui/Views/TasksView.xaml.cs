// SPDX-License-Identifier: AGPL-3.0-only
// SPDX-FileCopyrightText: 2026 MabaAssistantBlueArchive contributors
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Maba.Gui.ViewModels;

namespace Maba.Gui.Views;

public partial class TasksView : UserControl
{
    public TasksView()
    {
        InitializeComponent();
    }

    // Task order: a task of the middle list is dragged by its grip and dropped on another task of
    // that list, taking its place. A fixed step has no grip and takes no drop.
    private Point _dragStart;
    private TaskItemViewModel? _dragItem;

    private void OnGripDown(object sender, MouseButtonEventArgs e)
    {
        _dragStart = e.GetPosition(this);
        _dragItem = (sender as FrameworkElement)?.DataContext as TaskItemViewModel;
    }

    private void OnGripMove(object sender, MouseEventArgs e)
    {
        if (_dragItem is null || e.LeftButton != MouseButtonState.Pressed) return;
        var now = e.GetPosition(this);
        if (Math.Abs(now.X - _dragStart.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(now.Y - _dragStart.Y) < SystemParameters.MinimumVerticalDragDistance) return;
        var item = _dragItem;
        _dragItem = null;
        DragDrop.DoDragDrop((DependencyObject)sender, item, DragDropEffects.Move);
    }

    // The row under the dragged task shows an outline in the accent colour.
    private void OnTaskDragOver(object sender, DragEventArgs e)
    {
        var ok = e.Data.GetDataPresent(typeof(TaskItemViewModel)) &&
                 (sender as FrameworkElement)?.DataContext is TaskItemViewModel { IsFixed: false };
        e.Effects = ok ? DragDropEffects.Move : DragDropEffects.None;
        if (ok && sender is Border border) border.SetResourceReference(Border.BorderBrushProperty, "Maba.Accent");
        e.Handled = true;
    }

    private void OnTaskDragLeave(object sender, DragEventArgs e)
    {
        if (sender is Border border) border.BorderBrush = Brushes.Transparent;
    }

    private void OnTaskDrop(object sender, DragEventArgs e)
    {
        OnTaskDragLeave(sender, e);
        if (e.Data.GetData(typeof(TaskItemViewModel)) is not TaskItemViewModel dragged) return;
        if ((sender as FrameworkElement)?.DataContext is not TaskItemViewModel target) return;
        if (DataContext is MainViewModel vm) vm.MoveTaskTo(dragged, vm.MiddleTasks.IndexOf(target));
        e.Handled = true;
    }

    // A long list scrolls while a task is dragged near its top or bottom edge.
    private void OnTaskListDragOver(object sender, DragEventArgs e)
    {
        if (VisualSearch.FindChild<ScrollViewer>(sender as DependencyObject) is not { } scroll) return;
        var y = e.GetPosition(scroll).Y;
        if (y < 40) scroll.ScrollToVerticalOffset(scroll.VerticalOffset - 12);
        else if (y > scroll.ActualHeight - 40) scroll.ScrollToVerticalOffset(scroll.VerticalOffset + 12);
    }
}
