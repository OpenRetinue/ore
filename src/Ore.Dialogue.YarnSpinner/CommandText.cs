// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text;

namespace Ore.Dialogue.YarnSpinner;

/// <summary>Takes the text of a command apart.</summary>
public static class CommandText
{
    /// <summary>The words of a command, the first of which is its name. A word with spaces stands in quotation marks, and a quotation mark in
    /// it after <c>\</c>.</summary>
    public static IReadOnlyList<string> Split(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        List<string> words = [];
        StringBuilder word = new();
        bool isQuoted = false;
        bool isWord = false;
        for (int index = 0; index < text.Length; index++)
        {
            char next = text[index];
            if (isQuoted && next == '\\' && index + 1 < text.Length && text[index + 1] is '"' or '\\')
            {
                word.Append(text[++index]);
            }
            else if (next == '"')
            {
                (isQuoted, isWord) = (!isQuoted, true);
            }
            else if (char.IsWhiteSpace(next) && !isQuoted)
            {
                End();
            }
            else
            {
                word.Append(next);
                isWord = true;
            }
        }
        End();
        return words;

        void End()
        {
            if (isWord)
            {
                words.Add(word.ToString());
                word.Clear();
                isWord = false;
            }
        }
    }
}
