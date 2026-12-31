// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Facts;
using Ore.Simulation.State;

namespace Ore.Simulation.Commands;

/// <summary>The command <c>set_fact {who} {fact} {to} {add}</c>, and what others need that set a fact of whom content names. An action that <c>sets</c> names an actor only by a role.</summary>
internal static class FactCommands
{
    public static void AddSetFact(GameCommands commands, FactNames names) =>
        Add(commands, names, "set_fact", static (rule, call, giver) => giver.Follow(rule.SetFact(RequestOf(call, call["who"]))));

    /// <param name="commands">The commands of the game.</param>
    /// <param name="names">Has the facts.</param>
    /// <param name="name">The name of the command.</param>
    /// <param name="start">Asks for what <see cref="RequestOf"/> gives.</param>
    public static void Add(GameCommands commands, FactNames names, string name, StartCommand start) => commands.Add(
        name,
        [
            CommandParameter.Somebody("who"),
            CommandParameter.Definition("fact", id => names.Find($"{FactNames.Owner}.{id.Value.Replace(':', '.')}")?.Fact, "a fact of actors ('sets' changes one of the world)"),
            CommandParameter.Text("to").AsOptional(),
            CommandParameter.Number("add").AsOptional(),
        ],
        start,
        findFault: given =>
            given.GetValueOrDefault("fact") is not FactDefinition fact ? null
            : fact.KeptBy is { } keeper ? $"'{fact.Id}' is set only by {keeper}."
            : given.ContainsKey("to") == given.ContainsKey("add") ? $"'{name}' needs either 'to' or 'add'."
            : given.ContainsKey("add") && fact.Type != FactType.Number ? $"'{fact.Id}' is no number, so nothing can be added to it."
            : given.TryGetValue("to", out object? to) && !fact.TryRead((string)to, out _) ? $"'{to}' is not a value of '{fact.Id}'."
            : null);

    public static SetFact RequestOf(CommandCall call, EntityId of)
    {
        FactDefinition fact = call.GetDefinition<FactDefinition>("fact");
        float? added = call.FindNumber("add");
        float value = added ?? (fact.TryRead(call.GetText("to"), out float read) ? read : throw new InvalidOperationException($"'{fact.Id}' gets no value."));
        return new(fact, value, of, call.Source) { Adds = added is not null };
    }
}
