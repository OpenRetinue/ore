// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;

namespace Ore.Simulation.Commands;

/// <summary>Those for whom a command does the same, one after the other, see <see cref="CommandParameter.Several"/>.</summary>
internal sealed record PersonNames(IReadOnlyList<PersonName> People)
{
    /// <summary>Whether the command is given once for all of them, see <see cref="CommandParameter.Actors"/>.</summary>
    public bool AreTogether { get; init; }

    /// <summary>Gives a name, a list of names or a place that is found from people with other names. A point has none.</summary>
    public static JsonElement Rename(JsonElement names, Func<string, string> rename)
    {
        return Change(names);

        JsonElement Change(JsonElement one) => one.ValueKind switch
        {
            JsonValueKind.String => JsonSerializer.SerializeToElement(WrittenPlace.Rename(one.GetString()!, rename)),
            JsonValueKind.Array => JsonSerializer.SerializeToElement(one.EnumerateArray().Select(Change)),
            JsonValueKind.Object => JsonSerializer.SerializeToElement(one.EnumerateObject().ToDictionary(static member => member.Name, member => member.Name is "before" or "between" or "of" ? Change(member.Value) : member.Value)),
            _ => one,
        };
    }

    /// <summary>Reads one name, or a list as JSON has it. Null if there is nobody in it, or something that is no such name.</summary>
    public static PersonNames? Read(string text, GameCommands commands)
    {
        if (!text.StartsWith('['))
        {
            return commands.FindPerson(text) is { } one ? new([one]) : null;
        }
        List<PersonName> people = [];
        try
        {
            using JsonDocument list = JsonDocument.Parse(text);
            foreach (JsonElement name in list.RootElement.EnumerateArray())
            {
                if (name.ValueKind != JsonValueKind.String || commands.FindPerson(name.GetString()!) is not { } person)
                {
                    return null;
                }
                people.Add(person);
            }
        }
        catch (JsonException)
        {
            return null;
        }
        return people.Count == 0 ? null : new([.. people.Distinct()]);
    }
}
