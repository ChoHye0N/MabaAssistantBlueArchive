// SPDX-License-Identifier: AGPL-3.0-only
// SPDX-FileCopyrightText: 2026 MabaAssistantBlueArchive contributors
using System.Collections;
using System.Resources;
using System.Windows;
using System.Windows.Media;

namespace Maba.Gui.Tests;

public static class FontTests
{
    // Body in the middle weight, emphasis and titles in the heavy one. The files have no hinting, so
    // the lighter weights (thin strokes at these sizes) are left out.
    private static readonly (string Weight, string File)[] Faces =
    {
        ("Maba.Weight.Body", "pretendard-medium.ttf"),
        ("Maba.Weight.Strong", "pretendard-bold.ttf"),
        ("Maba.Weight.Title", "pretendard-bold.ttf"),
    };

    [TestCase]
    public static void FontsAreEmbedded()
    {
        var assembly = typeof(Maba.Gui.App).Assembly;
        using var stream = assembly.GetManifestResourceStream(assembly.GetName().Name + ".g.resources");
        T.Check(stream != null);
        if (stream == null) return;
        using var reader = new ResourceReader(stream);
        var keys = reader.Cast<DictionaryEntry>().Select(entry => (string)entry.Key).ToHashSet();
        foreach (var face in Faces) T.Check(keys.Contains("resources/fonts/" + face.File));
    }

    // A family name that does not match the files would fall back to a Windows font without any error.
    [TestCase]
    public static void TheBundledFamilyResolvesInTheWeightsInUse()
    {
        Host.App();
        var fonts = new ResourceDictionary
        {
            Source = new Uri("pack://application:,,,/MabaAssistantBlueArchive;component/Themes/Fonts.xaml", UriKind.Absolute),
        };
        var family = fonts["Maba.Font"] as FontFamily;
        T.Check(family != null);
        if (family == null) return;
        foreach (var face in Faces)
        {
            var weight = fonts[face.Weight] as FontWeight?;
            T.Check(weight != null);
            if (weight == null) continue;
            var found = new Typeface(family, FontStyles.Normal, weight.Value, FontStretches.Normal).TryGetGlyphTypeface(out var glyphs);
            T.Check(found && glyphs.FontUri.ToString().EndsWith(face.File, StringComparison.OrdinalIgnoreCase));
        }
        T.Check(fonts["Maba.Size.Title"] is double title && title == 20);
        T.Check(fonts["Maba.Size.Body"] is double body && body == 15);
        T.Check(fonts["Maba.Size.Caption"] is double caption && caption == 13);
    }
}
