// SPDX-License-Identifier: AGPL-3.0-only
// SPDX-FileCopyrightText: 2026 MabaAssistantBlueArchive contributors
using System.Text.Json.Nodes;
using Maba.Gui.Native;

namespace Maba.Gui.Tests;

// The one place tests build what Core would report, so a new field is added here once.
public static class Make
{
    public static CoreTask Task(string id, string pin = "", params CoreSetting[] settings) =>
        new(id, id, Array.Empty<string>(), "ready", true, false, settings) { Pin = pin };

    // The values of a task event, as Core sends them.
    public static JsonObject Json(string json) => JsonNode.Parse(json)!.AsObject();

    // The data's order used by the run-order tests: `before` is pinned first, `info` last.
    public static IReadOnlyList<CoreTask> FiveTasks() => new[]
    {
        Task("before", "first"), Task("cafe"), Task("craft"), Task("shop"), Task("info", "last"),
    };
}
