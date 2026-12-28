// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Content;

/// <summary>One thing wrong with the content, and where it is.</summary>
public sealed record ContentProblem
{
    /// <summary>The file, or the folder when the problem is about a whole folder.</summary>
    public required string Path { get; init; }

    /// <summary>The kind of problem.</summary>
    public required ContentErrorCode Code { get; init; }

    /// <summary>What is wrong, for a person to read.</summary>
    public required string Message { get; init; }

    /// <summary>The value at fault, such as <c>$.size</c>, when the problem is inside the file.</summary>
    public string? JsonPath { get; init; }

    /// <summary>The line, from 1, when the problem was found in text.</summary>
    public long? Line { get; init; }

    /// <summary>The place in the line where reading stopped, from 1, counted in UTF-8 bytes. For a value of the wrong
    /// type that is just after the value; in a definition that inherits it is where the value starts.</summary>
    public long? Column { get; init; }

    /// <summary>Orders problems by file, then by place in the file.</summary>
    internal static IComparer<ContentProblem> ByPlace { get; } = Comparer<ContentProblem>.Create(static (left, right) =>
    {
        int order = string.CompareOrdinal(left.Path, right.Path);
        order = order != 0 ? order : Nullable.Compare(left.Line, right.Line);
        order = order != 0 ? order : Nullable.Compare(left.Column, right.Column);
        order = order != 0 ? order : string.CompareOrdinal(left.JsonPath, right.JsonPath);
        order = order != 0 ? order : string.CompareOrdinal(left.Code.Value, right.Code.Value);
        return order != 0 ? order : string.CompareOrdinal(left.Message, right.Message);
    });

    /// <summary>The problem as one line, <c>path(line,column): CODE: message</c>, or <c>path: CODE: message</c> when no place in the text is known.</summary>
    public override string ToString() =>
        Line is { } line ? $"{Path}({line},{Column}): {Code}: {Message}" : $"{Path}: {Code}: {Message}";
}
