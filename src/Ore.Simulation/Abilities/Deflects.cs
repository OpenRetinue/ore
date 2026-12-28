// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json.Serialization;
using Ore.Content;
using Ore.Content.Formulas;
using Ore.Simulation.Rules;

namespace Ore.Simulation.Abilities;

/// <summary>Where a shot goes that somebody turns away.</summary>
public enum DeflectsTo
{
    /// <summary>It is gone.</summary>
    Nowhere,

    /// <summary>It falls to the ground.</summary>
    Ground,

    /// <summary>To whoever shot it, if it can reach them.</summary>
    Shooter,

    /// <summary>To the nearest of <see cref="Deflects.Targets"/> beside the shooter whom it can reach in a clear line.</summary>
    Nearest,

    /// <summary>To whomever the body uses an ability on, or has the order to, if they are among <see cref="Deflects.Targets"/> and it can reach them in a clear line.</summary>
    CurrentTarget,

    /// <summary>Level, to where the body looks.</summary>
    Facing,

    /// <summary>Off the body, by the angle at which it came.</summary>
    Bounce,
}

/// <summary>Its owner, or whoever wears it, turns shots away before they strike. Content calls it <c>abilities:deflects</c>.</summary>
/// <remarks>A volume turns away those that come to its surface from outside. What is said here of whoever is struck then goes for whoever made it, and with nobody there it turns the
/// shots of everybody. A game in which somebody aims in another way, such as with a pointer, answers <see cref="Projectiles.IDeflectProjectiles"/> with a rule of its own.</remarks>
/// <param name="To">Where they go. The first that is possible counts, and if none is, they fly back the way they came.</param>
public sealed record Deflects([property: JsonConverter(typeof(OneOrMoreJsonConverter<DeflectsTo>))] IReadOnlyList<DeflectsTo> To) : RuleParameters
{
    /// <summary>To whom <see cref="DeflectsTo.Nearest"/> and <see cref="DeflectsTo.CurrentTarget"/> send them, with the names of <see cref="AbilityDefinition.Targets"/>.</summary>
    [JsonConverter(typeof(OneOrMoreJsonConverter<string>))]
    public IReadOnlyList<string> Targets { get; init; } = [Enemy];

    /// <summary>What a shot that bounces loses of its speed, or null for nothing.</summary>
    public DeflectsBounce? Bounce { get; init; }

    /// <summary>By how much a shot that flies on misses by chance, or null for not at all. The formulas read whoever is struck without a role, and the shooter as
    /// <c>source</c>. One that names the shooter is 0 once they are gone.</summary>
    public AbilityStraying? Strays { get; init; }

    /// <summary>How likely it is, where 1 is always. It reads whoever is struck without a role, and the shooter as <c>source</c>. If it names the shooter, it is 0 once
    /// they are gone.</summary>
    public Formula Chance { get; init; } = Formula.FromNumber(1);

    /// <summary>How wide it opens to the front of the body, in degrees. It goes by where the shot comes from.</summary>
    public float Angle { get; init; } = 360;

    /// <summary>The marks of which the ability of a shot needs one, or none for all shots.</summary>
    public IReadOnlyList<DefinitionId> Marks { get; init; } = [];

    /// <summary>The marks with which the ability of a shot is left out.</summary>
    public IReadOnlyList<DefinitionId> ExceptMarks { get; init; } = [];

    /// <summary>Whose shots, as seen by whoever is struck, with the names of <see cref="AbilityArea.Counts"/>. Those of nobody, or of somebody who is gone, count always.</summary>
    [JsonConverter(typeof(OneOrMoreJsonConverter<string>))]
    public IReadOnlyList<string> Counts { get; init; } = [Enemy];

    /// <summary>After how many shots the rule ends, or null for never.</summary>
    public int? Shots { get; init; }

    /// <summary>What each shot costs, by the names of <see cref="AbilityOptions.Amounts"/>. Whoever cannot pay all of it does not turn it.</summary>
    public IReadOnlyDictionary<string, float> Costs { get; init; } = new Dictionary<string, float>();

    /// <summary>Whether a shot that falls to the ground does there what it does.</summary>
    public bool Bursts { get; init; }

    private const string Enemy = "enemy";
}

/// <summary>What is left of the speed of a shot that bounces off somebody.</summary>
public sealed record DeflectsBounce
{
    /// <summary>The share of the speed towards the body that comes back, above 0 and up to 1.</summary>
    public float Elasticity { get; init; } = 1;

    /// <summary>The share of the speed along the body that is lost, from 0 to below 1.</summary>
    public float Friction { get; init; }
}

/// <param name="Turned">How many shots it has turned.</param>
internal readonly record struct DeflectsState(int Turned);
