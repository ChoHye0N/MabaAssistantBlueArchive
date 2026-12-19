// SPDX-License-Identifier: AGPL-3.0-only
// SPDX-FileCopyrightText: 2026 MabaAssistantBlueArchive contributors
using System.Text.Json.Nodes;

namespace Maba.Gui.Tests;

// The one place tests build what Core would report, so a new field is added here once.
public static class Make
{
    // The values of a task event, as Core sends them.
    public static JsonObject Json(string json) => JsonNode.Parse(json)!.AsObject();
}
