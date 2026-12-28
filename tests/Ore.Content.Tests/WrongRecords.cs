// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Content.Tests;

/// <summary>A record of content with one mistake.</summary>
/// <param name="Members">What it has. Unless it begins with an id, it gets one.</param>
/// <param name="Message">A part of what the problem says.</param>
/// <param name="Path">Where in the record the problem is, such as <c>.body.radius</c>, or empty if that is left open.</param>
internal sealed record WrongRecord(string Members, string Message, string Path = "");

/// <summary>Loads many wrong records together, since a load reports all of its problems.</summary>
internal static class WrongRecords
{
    private const int FirstLine = 2;

    /// <summary>Checks that each record is one problem, at its own line and with its own message, and names each that is not. A mistake that is found early in a load hides those that are found
    /// later, so the rest is loaded again without the records that had their problem.</summary>
    /// <param name="file">The file that they are in.</param>
    /// <param name="load">Loads the file with these records at its beginning, one in a line from the second on.</param>
    /// <param name="records">The records.</param>
    /// <param name="write">Makes the members of a record of those that are given, such as an entity of the members of its rule.</param>
    public static void AssertEachIsAProblem(string file, Func<string, IReadOnlyList<ContentProblem>> load, WrongRecord[] records, Func<string, string>? write = null)
    {
        List<string> faults = [];
        List<WrongRecord> left = [.. records];
        while (left.Count > 0)
        {
            ILookup<int, ContentProblem> found = load(string.Join(",\n", left.Select((record, index) => Write(write is null ? record.Members : write(record.Members), index))))
                .ToLookup(problem => problem.Path == file && problem.Line is { } line && line >= FirstLine && line < FirstLine + left.Count ? (int)line - FirstLine : -1);
            faults.AddRange(found[-1].Select(static problem => $"In none of the records: {problem}"));
            for (int index = 0; index < left.Count; index++)
            {
                ContentProblem[] ofRecord = [.. found[index]];
                if (ofRecord.Length > 1 || (ofRecord is [ContentProblem only] && !IsMeant(left[index], only, index)))
                {
                    faults.Add(Describe(left[index], string.Join("\n        ", ofRecord.Select(static problem => $"{problem.JsonPath} {problem.Message}"))));
                }
            }
            if (!found.Any(static one => one.Key >= 0))
            {
                faults.AddRange(left.Select(static record => Describe(record, "nothing")));
                break;
            }
            left = [.. left.Where((_, index) => !found.Contains(index))];
        }
        Assert.IsEmpty(faults, "\n" + string.Join("\n", faults));
    }

    private static string Write(string members, int index) => members.TrimStart().StartsWith("\"id\"", StringComparison.Ordinal) ? $"{{{members}}}" : $$"""{ "id": "wrong_{{index}}", {{members}} }""";

    private static bool IsMeant(WrongRecord record, ContentProblem problem, int index) =>
        problem.Message.Contains(record.Message, StringComparison.Ordinal) && (record.Path.Length == 0 || problem.JsonPath == $"$[{index}]{record.Path}");

    private static string Describe(WrongRecord record, string says) => $"{record.Members.Trim()}\n  should say: {record.Path} {record.Message}\n  says: {says}";
}
