// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Globalization;
using System.Text.RegularExpressions;
using Yarn.Markup;

namespace Ore.Dialogue.YarnSpinner;

/// <summary>Reads the markup in a text, such as <c>[plural value={0} one="coin" other="coins" /]</c>.</summary>
public static partial class YarnMarkup
{
    // The parser adds these to the marks by itself.
    private static readonly string[] OfTheParser = ["trimwhitespace", "_internalIncrementingProperty"];

    /// <summary>Why the markup in a text cannot be read, or null, such as to check a translation.</summary>
    /// <param name="text">The text, with <c>{0}</c> where a value goes.</param>
    /// <param name="language">Its language, such as <c>de</c>.</param>
    public static string? Check(string text, string language)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(language);
        List<LineParser.MarkupDiagnostic> wrong = Parse(Value().Replace(text, "1"), language).diagnostics;
        return wrong.Count == 0 ? null : wrong[0].Message;
    }

    /// <summary>The words without markup and without who says them, and what is marked in them. Markup that cannot be read is shown as it is.</summary>
    internal static (string? Speaker, string Text, IReadOnlyList<ScriptMark> Marks) Read(string text, string language)
    {
        (MarkupParseResult markup, List<LineParser.MarkupDiagnostic> wrong) = Parse(text, language);
        if (wrong.Count > 0)
        {
            return (null, text, []);
        }
        string? speaker = null;
        if (markup.TryGetAttributeWithName(LineParser.CharacterAttribute, out MarkupAttribute attribute))
        {
            attribute.TryGetProperty(LineParser.CharacterAttributeNameProperty, out speaker);
            markup = markup.DeleteRange(attribute);
        }
        string words = markup.Text.Trim();
        return (speaker, words, markup.Attributes.Count == 0 ? [] : MarksOf(markup, words.Length));
    }

    private static ScriptMark[] MarksOf(MarkupParseResult markup, int length)
    {
        int cut = markup.Text.Length - markup.Text.TrimStart().Length;
        return [.. markup.Attributes.Where(attribute => attribute.Name != LineParser.NoMarkupAttribute).Select(attribute =>
        {
            int start = Math.Clamp(attribute.Position - cut, 0, length);
            int end = Math.Clamp(attribute.Position + attribute.Length - cut, start, length);
            return new ScriptMark(attribute.Name, start, end - start, attribute.Properties.Where(one => !OfTheParser.Contains(one.Key)).ToDictionary(one => one.Key, one => TextOf(one.Value)));
        })];
    }

    private static string TextOf(MarkupValue value) =>
        value.Type == MarkupValueType.Bool ? (value.BoolValue ? "true" : "false") : value.ToString(CultureInfo.InvariantCulture);

    [GeneratedRegex(@"\{\d+\}")]
    private static partial Regex Value();

    private static (MarkupParseResult markup, List<LineParser.MarkupDiagnostic> diagnostics) Parse(string text, string language)
    {
        LineParser parser = new();
        BuiltInMarkupReplacer words = new();
        foreach (string marker in (string[])["select", "plural", "ordinal"])
        {
            parser.RegisterMarkerProcessor(marker, words);
        }
        return parser.ParseStringAndIncludeMarkupDiagnostics(text, language, true);
    }
}
