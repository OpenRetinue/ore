// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;

namespace Ore.Content.Inheritance;

/// <summary>Finds where parents that know nothing of each other want different values for a member. Their order must not decide that silently.</summary>
internal static class DeclarationConflicts
{
    public static void Find(Declaration declaration, MergeMarks marks, List<ContentProblem> problems)
    {
        if (declaration.Parents.Count > 1)
        {
            Find(
                declaration, [.. declaration.Above.Select(static one => (one, one.Body))], declaration.Body, marks, "", problems);
        }
    }

    private static void Find(
        Declaration declaration, List<(Declaration By, JsonElement Value)> layers, JsonElement own, MergeMarks? marks, string path,
        List<ContentProblem> problems)
    {
        foreach (string name in layers.SelectMany(static layer => layer.Value.EnumerateObject()).Select(static member => member.Name).Distinct())
        {
            bool isDecided = own.ValueKind == JsonValueKind.Object && own.TryGetProperty(name, out _);
            JsonElement decided = isDecided ? own.GetProperty(name) : default;
            if ((path.Length == 0 && name is DefinitionInheritance.IdMember or DefinitionInheritance.ParentMember) || (isDecided && decided.ValueKind != JsonValueKind.Object))
            {
                continue;
            }
            List<(Declaration By, JsonElement Value)> writers = [];
            foreach ((Declaration by, JsonElement value) in layers)
            {
                if (value.TryGetProperty(name, out JsonElement written))
                {
                    writers.Add((by, written));
                }
            }
            // Whoever inherits from another knows its value and has changed it on purpose.
            List<(Declaration By, JsonElement Value)> last =
                [.. writers.Where(writer => !writers.Exists(other => other.By.Above.Contains(writer.By)))];
            MergeMarks? member = marks?.Of(name);
            if (member is not { Whole: true } && last.TrueForAll(static writer => writer.Value.ValueKind == JsonValueKind.Object))
            {
                Find(
                    declaration,
                    writers.FindAll(static writer => writer.Value.ValueKind == JsonValueKind.Object),
                    decided,
                    member,
                    $"{path}{name}.",
                    problems);
            }
            else if ((!isDecided || (member is not { Whole: true } && writers.Exists(IsAddedTo)))
                && last.Find(writer => !JsonElement.DeepEquals(writer.Value, last[0].Value)) is { By: { } other }
                && !declaration.Parents.Exists(parent => parent.Above.Append(parent) is var known && known.Contains(other) && known.Contains(last[0].By)))
            {
                problems.Add(declaration.Source.Entry.Problem(
                    ContentErrors.Conflict,
                    $"'{last[0].By.Source.Id}' and '{other.Source.Id}' have different values for '{path}{name}', so write here which one it is.",
                    $"$.{DefinitionInheritance.ParentMember}"));
            }

            // Whether the table of a parent shows through the own one, unless another parent takes it away in any order.
            bool IsAddedTo((Declaration By, JsonElement Value) writer) =>
                !last.Exists(other => other.Value.ValueKind != JsonValueKind.Object && other.By.Above.Contains(writer.By))
                && ShowsThrough(writer.Value, decided, member);
        }
    }

    // Whether a table has something that another one laid over it does not decide.
    private static bool ShowsThrough(JsonElement table, JsonElement over, MergeMarks? marks) =>
        table.ValueKind == JsonValueKind.Object && table.EnumerateObject().Any(member =>
            member.Value.ValueKind != JsonValueKind.Null
            && (!over.TryGetProperty(member.Name, out JsonElement own)
                || (own.ValueKind == JsonValueKind.Object && marks?.Of(member.Name) is var inside && inside is not { Whole: true }
                    && ShowsThrough(member.Value, own, inside))));
}
