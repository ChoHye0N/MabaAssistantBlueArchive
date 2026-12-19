// SPDX-License-Identifier: AGPL-3.0-only
// SPDX-FileCopyrightText: 2026 MabaAssistantBlueArchive contributors
using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Maba.Gui.ViewModels;

namespace Maba.Gui.Views;

public partial class LogView : UserControl
{
    private MainViewModel? _model;

    public LogView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) =>
        {
            if (_model is not null) _model.Log.CollectionChanged -= ScrollLogToEnd;
            _model = DataContext as MainViewModel;
            if (_model is not null) _model.Log.CollectionChanged += ScrollLogToEnd;
        };
    }

    // The newest line is at the bottom. Scrolling waits until the list has laid out the new line
    // (ScrollIntoView on a virtualized list jumped back to the top), and the tab opens at the end too.
    private void ScrollLogToEnd(object? sender, NotifyCollectionChangedEventArgs e) => ScrollLogToEnd();

    private void ScrollLogToEnd() =>
        Dispatcher.BeginInvoke(DispatcherPriority.Background, () => VisualSearch.FindChild<ScrollViewer>(LogList)?.ScrollToEnd());

    private void OnLogVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is true) ScrollLogToEnd();
    }
}
