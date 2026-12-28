// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;

namespace Ore.Content.Reading;

/// <summary>A place in a UTF-8 text: its index, line and column, all from 0.</summary>
internal readonly record struct TextPlace(int Index, long Line, long Column)
{
    public static TextPlace OfFirstToken(ReadOnlySpan<byte> text, JsonReaderOptions options)
    {
        Utf8JsonReader reader = new(text, options);
        reader.Read();
        return default(TextPlace).MovedTo(text, (int)reader.TokenStartIndex);
    }

    // Counts only the text in between, so that a walk through a long list counts each byte once.
    public TextPlace MovedTo(ReadOnlySpan<byte> text, int index)
    {
        ReadOnlySpan<byte> between = text[Index..index];
        int lastBreak = between.LastIndexOf((byte)'\n');
        return lastBreak < 0
            ? new TextPlace(index, Line, Column + between.Length)
            : new TextPlace(index, Line + between.Count((byte)'\n'), between.Length - lastBreak - 1);
    }
}
