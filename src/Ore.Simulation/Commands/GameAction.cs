// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;
using System.Text.Json.Serialization;
using Ore.Content.Formulas;
using Ore.Simulation.Facts;
using Ore.Simulation.Rules;

namespace Ore.Simulation.Commands;

/// <summary>Something that content does, in a trigger or a scene: a command of the game with its arguments, as in
/// <c>{ "command": "hurt", "who": "activator", "damage": 15 }</c>, a rule to attach, as in
/// <c>{ "attach": { "rule": "burning" }, "to": "activator" }</c>, or facts to change, as in
/// <c>{ "sets": [{ "fact": "was_ambushed", "to": true }] }</c>.</summary>
public record GameAction
{
    /// <summary>The name of the command, or null if it does something else.</summary>
    public string? Command { get; init; }

    /// <summary>The rule that <see cref="To"/> gets, or null if it does something else.</summary>
    public RuleParameters? Attach { get; init; }

    /// <summary>Who gets the rule: a role, or a thing of a level. For a command it is an argument, which here can be only a text or a point.</summary>
    [JsonConverter(typeof(NameOrPointJsonConverter))]
    public string? To { get; init; }

    /// <summary>The facts that it changes, all in one step, or null if it does something else.</summary>
    public IReadOnlyList<FactChange>? Sets { get; init; }

    /// <summary>What has to hold when its turn comes, or it is left out.</summary>
    public Condition? When { get; init; }

    /// <summary>How likely it is done when its turn comes, from 0 for never to 1 for always, or null for always. It is drawn once, after <see cref="When"/>.</summary>
    public Formula? Chance { get; init; }

    /// <summary>Whether it is done this time, if its <see cref="Chance"/> can be read.</summary>
    internal bool Draw(RuleContext rule, FactScope scope) => Chance is null || rule.Random.Chance(Chance.Evaluate(scope));

    /// <summary>What the command is given, by the names of its parameters.</summary>
    [JsonExtensionData]
    public Dictionary<string, JsonElement> Arguments { get; init; } = [];
}
