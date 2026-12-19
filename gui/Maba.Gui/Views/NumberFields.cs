// SPDX-License-Identifier: AGPL-3.0-only
// SPDX-FileCopyrightText: 2026 MabaAssistantBlueArchive contributors
using System.Windows;
using System.Windows.Data;
using Wpf.Ui.Controls;

namespace Maba.Gui.Views;

// A number field that is emptied, or left with text that is no number, has no value. The setting behind
// it keeps the last number, so the field shows that number again instead of staying empty.
internal static class NumberFields
{
    private static bool _registered;

    public static void Register()
    {
        if (_registered) return;
        _registered = true;
        EventManager.RegisterClassHandler(typeof(NumberBox), NumberBox.ValueChangedEvent, new RoutedEventHandler(OnValueChanged));
    }

    private static void OnValueChanged(object sender, RoutedEventArgs e)
    {
        if (sender is not NumberBox { Value: null } field) return;
        if (BindingOperations.GetBindingExpression(field, NumberBox.ValueProperty) is not { } binding) return;
        binding.UpdateTarget();
    }
}
