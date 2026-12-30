// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json.Serialization;
using Ore.Content;
using Ore.Content.Formulas;
using Ore.Simulation.Actors;
using Ore.Simulation.Combat;
using Ore.Simulation.Commands;
using Ore.Simulation.Definitions;
using Ore.Simulation.Facts;

namespace Ore.Simulation.Abilities;

/// <summary>Something that an ability does: one of the shared actions, whose roles are <c>user</c> and <c>target</c>, or a blow, a shot, an
/// area, a chain, something later or a change of amounts, as in <c>{ "strike": { "push": 400 } }</c>. Whatever needs a target is left out where there is none.</summary>
public sealed record AbilityEffect : GameAction
{
    /// <summary>A blow at the target, or null.</summary>
    public AbilityStrike? Strike { get; init; }

    /// <summary>What it shoots, or null.</summary>
    public AbilityShooting? Shoot { get; init; }

    /// <summary>An area in which everybody gets its effects, or null.</summary>
    public AbilityArea? Area { get; init; }

    /// <summary>What goes from the target on to others near them, or null.</summary>
    public AbilityChain? Chain { get; init; }

    /// <summary>The ability whose shots with <see cref="AbilityShooting.Orbits"/> it lets go: all that circle around the user fly at the target or the point, with the time that they have as new ones. Or null.</summary>
    public DefinitionId? Releases { get; init; }

    /// <summary>What happens some time later, or null.</summary>
    public AbilityDelay? Delayed { get; init; }

    /// <summary>Harm that comes little by little and is no blow, such as bleeding, to the one in <see cref="GameAction.To"/>, or null.</summary>
    public AbilityWound? Harms { get; init; }

    /// <summary>How much of which amounts, with the names of <see cref="AbilityOptions.Amounts"/>, the one in <see cref="GameAction.To"/> gets, or
    /// loses if it is below 0, as in <c>{ "gives": { "mana": 10 }, "to": "user" }</c>. If life is among them, it heals, and nothing
    /// below 0 does anything.</summary>
    public IReadOnlyDictionary<string, Formula>? Gives { get; init; }

    /// <summary>With <see cref="Gives"/>, and always with <see cref="Harms"/>: over how many seconds they get all of it, in beats of about <see cref="Every"/>, or null for at once. If only a share is taken of an item, it
    /// lasts that share of the time. Nothing below 0 does anything. It is the rule <see cref="HealOverTime"/> or <see cref="HarmOverTime"/>, which needs
    /// <see cref="CombatRules.AddLifeEffects"/>.</summary>
    public Formula? Over { get; init; }

    /// <summary>With <see cref="Over"/>: about how many seconds are between two beats, or null for 1. A whole number of beats fills the time, and all together bring the same whatever it is. If the time
    /// is shorter, there is one beat.</summary>
    public float? Every { get; init; }

    /// <inheritdoc cref="OverTime.BeatsAtStart"/>
    public bool BeatsAtStart { get; init; }

    /// <summary>With <see cref="Over"/>: what happens while something is still coming to the same amount from another gift. <see cref="SecondDose.Adds"/>, as without it,
    /// lets both go on side by side, and <see cref="SecondDose.Extends"/> adds up what is left of the two and their times. With <see cref="SecondDose.Joins"/>
    /// what is left comes after the new gift, as fast as that. For <see cref="Harms"/> it is about harm of the same <see cref="AbilityWound.Stack"/>, and is anything but these two.</summary>
    public SecondDose? Again { get; init; }
}

/// <summary>Harm that comes over the time in <see cref="AbilityEffect.Over"/> as the rule <see cref="HarmOverTime"/>, worked out once when it is given.</summary>
public sealed record AbilityWound : INamesHarmKind
{
    /// <summary>The kind of harm, or null for harm without one.</summary>
    public DefinitionId? Kind { get; init; }

    /// <summary>How much in all, before what its source deals more and the target resists. Nothing below 0 does anything.</summary>
    public required Formula Amount { get; init; }

    /// <inheritdoc cref="OverTime.Stack"/>
    public string? Stack { get; init; }

    IEnumerable<(string Member, DefinitionId Kind)> INamesHarmKind.Named => Kind is { } kind ? [(".kind", kind)] : [];
}

/// <summary>One shot or several, which do <see cref="AbilityDefinition.OnHit"/> where they end.</summary>
public sealed record AbilityShooting
{
    /// <summary>What flies, with <see cref="EntityDefinition.Projectile"/>.</summary>
    public required DefinitionReference<EntityDefinition> What { get; init; }

    /// <summary>Where they begin. In <see cref="AbilityDefinition.OnHit"/> that is always where the shot ended.</summary>
    public ShotOrigin From { get; init; }

    /// <summary>With <see cref="ShotOrigin.Above"/>: how far above what they are aimed at they begin, in metres.</summary>
    public float? Height { get; init; }

    /// <summary>With <see cref="ShotOrigin.Above"/>: how many degrees off the upright they come down, from 0 to 80. They come from the side of the user.</summary>
    public float Slant { get; init; }

    /// <summary>With <see cref="ShotOrigin.Above"/>: what a roof over the target does.</summary>
    public ShotRoof Roof { get; init; }

    /// <summary>The place on the body of <see cref="From"/>, or on an item that they have in use, from which they leave, by its name in <see cref="EntityDefinition.AttachmentPoints"/>. Whoever has
    /// none of this name shoots as without it. Null for <see cref="AbilityDefinition.AttachmentPoint"/>, and without that for <see cref="EntityDefinition.AttachmentPoint"/> of the item that gives the ability or of the weapon that strikes, or else for
    /// <see cref="AbilityOptions.GetShotStart"/>.</summary>
    public string? AttachmentPoint { get; init; }

    /// <summary>At whom they are aimed.</summary>
    public ShotAim To { get; init; }

    /// <summary>Who can be the <see cref="ShotAim.Nearest"/> or <see cref="ShotAim.Among"/> those who share the shots, with the names of <see cref="AbilityDefinition.Targets"/>, or null for
    /// enemies.</summary>
    [JsonConverter(typeof(OneOrMoreJsonConverter<string>))]
    public IReadOnlyList<string>? Targets { get; init; }

    /// <summary>How far from where they begin the <see cref="ShotAim.Nearest"/> can be, or how far from the target those who share the shots, in metres.</summary>
    public Formula? Within { get; init; }

    /// <summary>With <see cref="ShotAim.Among"/>: how many share the shots at most, with the target, or null for as many as there are shots.</summary>
    public Formula? Most { get; init; }

    /// <summary>With <see cref="ShotAim.Among"/>: whether only those share the shots, beside the target, whom one can reach in a clear line as they are chosen. Otherwise a shot at
    /// somebody behind a wall is lost.</summary>
    public bool NeedsSight { get; init; }

    /// <summary>What makes somebody the better one of <see cref="Targets"/>, as <see cref="AbilityChain.Prefers"/>, or null to go by the distance alone.</summary>
    public IReadOnlyDictionary<string, Formula>? Prefers { get; init; }

    /// <summary>How many leave, or null for one. With <see cref="ShotAim.Nearest"/> no more than there are targets.</summary>
    public Formula? Count { get; init; }

    /// <summary>Seconds between two of them, or null if they leave together. Each is aimed as it leaves.</summary>
    public Formula? Every { get; init; }

    /// <summary>The angle between the first and the last of them in degrees, up to 360 for all around.</summary>
    public float Spread { get; init; }

    /// <summary>How many degrees above the level they leave, from -90 to 90, toward the target but whatever its height. Null aims at the target, and is 0 in
    /// <see cref="AbilityDefinition.OnHit"/>, where the fan lies level.</summary>
    public float? Elevation { get; init; }

    /// <summary>Whether each is aimed at where its target will be when it arrives, if they go on as they do now, see <see cref="WorldView.GetCourse"/>. Whoever cannot be met is aimed at
    /// where they are.</summary>
    public bool Leads { get; init; }

    /// <summary>By how much each is turned by chance after it is aimed, or null for none that strays. Not in <see cref="AbilityDefinition.OnHit"/>.</summary>
    public AbilityStraying? Strays { get; init; }

    /// <summary>The ring in which they circle around the user in place of flying at somebody, or null.</summary>
    public AbilityOrbits? Orbits { get; init; }

    /// <summary>With <see cref="Orbits"/>: how many of them the user can have at once, at least 1, or null for any number. The oldest go out for new ones.</summary>
    public Formula? Limit { get; init; }

    /// <summary>In <see cref="AbilityDefinition.OnHit"/>: whether they can strike those again whom the shot has struck out of which they come.</summary>
    public bool Again { get; init; }

    /// <summary>In <see cref="AbilityDefinition.OnHit"/>: what happens where each of these ends, as there. It shoots nothing more.</summary>
    public IReadOnlyList<AbilityEffect> OnHit { get; init; } = [];
}

/// <summary>A ring around the user in which shots circle, evenly apart. They go along with the user, strike nobody whom something solid parts from the user, and go out with them.</summary>
/// <param name="Radius">In metres, above 0.</param>
public sealed record AbilityOrbits(float Radius)
{
    /// <summary>How far the middle of the ring is above the ground where the user stands, in metres, or null for the middle of their body.</summary>
    public float? Height { get; init; }

    /// <summary>By how many degrees the ring leans to the side, from -90 to 90, seen in the direction in which the user looks as it begins. Above 0 it is higher on the left.</summary>
    public float Tilt { get; init; }

    /// <summary>Whether they go round the other way, clockwise as seen from above.</summary>
    public bool IsReversed { get; init; }
}

/// <summary>Where shots begin.</summary>
public enum ShotOrigin
{
    /// <summary>At the user.</summary>
    User,

    /// <summary>At the middle of the target, whom they pass over. If the target has died or is gone by then, where they were.</summary>
    Target,

    /// <summary>Above what they are aimed at, by <see cref="AbilityShooting.Height"/>.</summary>
    Above,
}

/// <summary>What something over the target does that stops shots, to one that comes from above.</summary>
public enum ShotRoof
{
    /// <summary>The shot begins right below it.</summary>
    Below,

    /// <summary>The shot begins above it, and ends there.</summary>
    Stops,
}

/// <summary>At whom shots are aimed.</summary>
public enum ShotAim
{
    /// <summary>At the target or the point, or in <see cref="AbilityDefinition.OnHit"/> onward in the way of the shot.</summary>
    Target,

    /// <summary>Each at another one of <see cref="AbilityShooting.Targets"/>, the nearest first, whom it can reach in a clear line. Without anybody none leaves.</summary>
    Nearest,

    /// <summary>In turn at the target and at those of <see cref="AbilityShooting.Targets"/> who are nearest to it, and again from the first if there are more shots. Who they are is
    /// settled at the effect. Not in <see cref="AbilityDefinition.OnHit"/>.</summary>
    Among,
}

/// <summary>By how much shots miss their aim by chance. Each is turned by angles of its own, drawn evenly between so far to the one side and as far to the other.</summary>
public sealed record AbilityStraying
{
    /// <summary>Up to how many degrees to the left and the right, or null for none.</summary>
    public Formula? Sideways { get; init; }

    /// <summary>Up to how many degrees up and down, or null for none.</summary>
    public Formula? Upward { get; init; }

    /// <summary>How likely each of them strays at all, from 0 to 1, or null for always.</summary>
    public Formula? Chance { get; init; }
}

/// <summary>Everybody in a sphere, or a part of it, around the target, the point or the place where a shot ended, or around the user. Or everybody in a lane that begins there.</summary>
public sealed record AbilityArea
{
    /// <summary>Its radius in metres, or null for a lane.</summary>
    public Formula? Sphere { get; init; }

    /// <summary>How long a lane is, in metres, or null for a sphere. It is a box that begins at the middle and goes where a cone with an <see cref="Angle"/> would open to, but also up
    /// or down.</summary>
    public Formula? Length { get; init; }

    /// <summary>With <see cref="Length"/>: how wide the lane is, in metres.</summary>
    public Formula? Width { get; init; }

    /// <summary>With <see cref="Length"/>: how high the lane is, in metres, or null for as high as it is wide.</summary>
    public Formula? Height { get; init; }

    /// <summary>Where its middle is.</summary>
    public AreaMiddle Around { get; init; }

    /// <summary>How wide it opens in degrees, measured on the level, above 0 and up to 360 for all around. Below that it counts whoever has the middle of their body within the
    /// angle. It opens from its middle toward the target or the point, and with the middle there, away from the user or onward in the way of the shot.</summary>
    public float Angle { get; init; } = 360;

    /// <summary>Whom it counts, with the names of <see cref="AbilityDefinition.Targets"/>.</summary>
    [JsonConverter(typeof(OneOrMoreJsonConverter<string>))]
    public required IReadOnlyList<string> Counts { get; init; }

    /// <summary>Whether nothing that stops shots may be between the middle and somebody.</summary>
    public bool NeedsSight { get; init; }

    /// <summary>The share of the harm and the push of its blows that is left at its edge.</summary>
    public float AtEdge { get; init; } = 1;

    /// <summary>How fast its edge moves out from the middle, in metres per second, or null for all at once. Each is reached once, when the edge comes to them.</summary>
    public float? Speed { get; init; }

    /// <summary>What happens for each of them, who then is the <c>target</c>.</summary>
    public required IReadOnlyList<AbilityEffect> Do { get; init; }
}

/// <summary>Where the middle of an <see cref="AbilityArea"/> is.</summary>
public enum AreaMiddle
{
    /// <summary>At the target, the point or the place where a shot ended.</summary>
    Target,

    /// <summary>At the user, wherever the ability is aimed. Without the user the area is left out.</summary>
    User,
}

/// <summary>A blow at the target.</summary>
public sealed record AbilityStrike
{
    /// <summary>Its harm, or null for the numbers of the weapon from <see cref="AbilityOptions.GetWeapon"/>.</summary>
    public IReadOnlyList<AbilityHarm>? Harm { get; init; }

    /// <summary>Which weapons strike, without <see cref="Harm"/>. A shot has the numbers of the first.</summary>
    public StrikeWeapons Weapons { get; init; }

    /// <summary>The push away from the user, in kilogram metres per second.</summary>
    public Formula? Push { get; init; }

    /// <summary>The chance to hit, where 1 is always. The weapon has its own.</summary>
    public Formula? HitChance { get; init; }

    /// <summary>The chance to be critical when it hits, where 1 is always, or null for 0. The weapon has its own.</summary>
    public Formula? CriticalChance { get; init; }

    /// <summary>What a critical blow does, as a factor of what was drawn, or null for twice as much. The weapon has its own.</summary>
    public Formula? CriticalFactor { get; init; }

    /// <summary>Whether the blow can be critical, whatever rules contribute to its chance.</summary>
    public bool CanBeCritical { get; init; } = true;
}

/// <summary>Which weapons a strike without harm of its own uses, among those of <see cref="AbilityOptions.GetWeapon"/>.</summary>
public enum StrikeWeapons
{
    /// <summary>The first.</summary>
    First,

    /// <summary>The one after the weapon that struck last this way, and the first after the last one. The weapons are told apart by the slots
    /// in which they are worn. If none is worn where the last one was, such as after a change of the set, it is the first.</summary>
    Alternate,

    /// <summary>All, one blow after the other. Each blow is avoided, critical and reacted to by itself, and those after one that kills the
    /// target are left out.</summary>
    All,
}

/// <summary>One kind of harm, drawn between two bounds.</summary>
public sealed record AbilityHarm : INamesHarmKind
{
    /// <summary>The kind of harm, or the default for harm without one.</summary>
    public DefinitionId Kind { get; init; }

    /// <summary>The least that is drawn.</summary>
    public required Formula Least { get; init; }

    /// <summary>Without it there is nothing to draw.</summary>
    public Formula? Most { get; init; }

    /// <summary>The chance that it is there.</summary>
    public double Chance { get; init; } = 1;

    IEnumerable<(string Member, DefinitionId Kind)> INamesHarmKind.Named => [(".kind", Kind)];

    /// <summary>The bounds between which it is drawn now, neither below 0.</summary>
    internal HarmRange WorkOut(FactScope scope)
    {
        float least = Math.Max(0, Least.Evaluate(scope));
        return new(Kind, least, Math.Max(0, Most?.Evaluate(scope) ?? least), Chance);
    }
}
