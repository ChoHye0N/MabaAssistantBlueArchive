// SPDX-License-Identifier: AGPL-3.0-only
// SPDX-FileCopyrightText: 2026 MabaAssistantBlueArchive contributors
using System.Windows;
using System.Windows.Controls;
using Maba.Gui.ViewModels;

namespace Maba.Gui.Views;

public partial class TaskSettingsView : UserControl
{
    public TaskSettingsView()
    {
        InitializeComponent();
    }
}

// Picks the template of a setting by the kind of its control: the resource "SettingControl.<kind>".
public sealed class SettingTemplateSelector : DataTemplateSelector
{
    public override DataTemplate? SelectTemplate(object? item, DependencyObject container) =>
        item is SettingItemViewModel setting && container is FrameworkElement element
            ? element.TryFindResource("SettingControl." + setting.Control) as DataTemplate
            : null;
}
