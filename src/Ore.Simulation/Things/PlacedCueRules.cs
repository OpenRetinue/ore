// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;
using Ore.Simulation.Facts;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;

namespace Ore.Simulation.Things;

/// <summary>The setup call for effects and sounds of a place.</summary>
public static class PlacedCueRules
{
    /// <summary>Adds the rule <see cref="PlacedCue"/>, which content calls <c>things:cue</c>.</summary>
    /// <exception cref="ArgumentException">It is added already.</exception>
    public static void AddPlacedCues(this GameSetup setup)
    {
        ArgumentNullException.ThrowIfNull(setup);
        setup.Rules.AddRule("things:cue", 1, new PlacedCueRule());
        setup.AddLastStep(() => setup.Content.FindAll<PlacedCue>(nested: true)
            .Where(found => found.Value.To?.Thing is { } thing && setup.PlacedThings?.TryGet(thing, out _) != true)
            .Select(static found => found.Problem($"There is no thing '{found.Value.To!.Thing}' in a level.", ".to")));
    }
}

internal sealed class PlacedCueRule : Rule<PlacedCue>
{
    // An item shows it where it lies, when nobody wears it.
    protected internal override SleepReasons GetStaysAwakeWhile(PlacedCue parameters) => SleepReasons.NotInUse;

    [IgnoreAllocation]
    protected internal override string? FindFault(PlacedCue parameters) =>
        string.IsNullOrWhiteSpace(parameters.What) ? "'what' names no cue"
        : !(parameters.Within > 0 && float.IsFinite(parameters.Within)) ? "'within' is above 0"
        : parameters.Again is { } again && !(again.Least > 0 && again.Most >= again.Least && float.IsFinite(again.Most)) ? "'again' has a 'least' above 0 and a 'most' that is not below it"
        : parameters.Again is not null && parameters.Each is not null ? "it has either 'again' or 'each'"
        : parameters.Each is { } each && (each.Fact.Type != FactType.Number || each.Role is not (null or FactNames.Owner)) ? $"'{each}' is no number of the world or of the owner"
        : parameters.Values?.FirstOrDefault(static one => one.Value.ValueKind is not (JsonValueKind.Number or JsonValueKind.String)).Key is { } wrong ? $"the value '{wrong}' is no number and no text"
        : null;
}
