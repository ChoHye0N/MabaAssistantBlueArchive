// SPDX-License-Identifier: AGPL-3.0-only
// SPDX-FileCopyrightText: 2026 MabaAssistantBlueArchive contributors
using System.Windows;

namespace Maba.Gui;

// UI text lookup from the merged Resources/Strings.<lang>.xaml dictionary.
// A missing key shows the key itself, so gaps are visible instead of silently blank.
public static class Strings
{
    public static string Get(string key) => Find(key) ?? key;

    // null when no table has the key: for texts that are optional (a hint, a group title).
    public static string? Find(string key) => Application.Current?.TryFindResource(key) as string;

    // The note of a label: the text under its key with ".Note", empty when there is none. It is drawn beside
    // the label, smaller and paler (Views/NotedText.cs).
    public static string Note(string key) => Find(key + ".Note") ?? "";

    public static string Format(string key, params object[] args) => string.Format(Get(key), args);
}
