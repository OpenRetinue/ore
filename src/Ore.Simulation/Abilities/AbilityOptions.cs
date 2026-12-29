// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Content;
using Ore.Simulation.Actors;
using Ore.Simulation.Combat;
using Ore.Simulation.Definitions;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.State;
using Ore.Simulation.Things;

namespace Ore.Simulation.Abilities;

/// <summary>What a game brings for its abilities.</summary>
public sealed record AbilityOptions
{
    /// <summary>The life that blows take and that says who is dead.</summary>
    public required Life Life { get; init; }

    /// <summary>The orders of actors, in whose line an ability waits with walks and other actions.</summary>
    public required ActorOrders Orders { get; init; }

    /// <summary>The line in which the actions of an actor wait for each other.</summary>
    public required StackId Actions { get; init; }

    /// <summary>What abilities shoot and create, from <see cref="EntityRules.AddEntities(Setup.GameSetup, EntityOptions?)"/>.</summary>
    public required EntityDefinitions Entities { get; init; }

    /// <summary>How fast somebody goes to a target, in metres per second.</summary>
    public required Func<WorldView, EntityId, float> GetSpeed { get; init; }

    /// <summary>Half of the width that somebody takes up in a fight, in metres and not below 0, for a range from <see cref="AbilityRangeFrom.Edges"/>, or null for the radius of their body.
    /// It is asked for many targets in a step, so it must not allocate. An ability in a direction looks for targets whose number is at most 2 m above the radius of their body.</summary>
    public Func<WorldView, EntityId, float>? GetHalfWidth { get; init; }

    /// <summary>What somebody is to the user, by name, such as <c>enemy</c>. Each is asked with the user first and then the target, who can be the
    /// user too. <c>self</c>, <c>dead</c> and <c>point</c> are there already.</summary>
    public IReadOnlyDictionary<string, Func<WorldView, EntityId, EntityId, bool>> TargetKinds { get; init; } =
        new Dictionary<string, Func<WorldView, EntityId, EntityId, bool>>();

    /// <summary>What abilities can cost and give, by name, beside <see cref="Amounts.GameAmounts"/>, which they know by themselves. Life can be given, which heals, and costs nothing.</summary>
    public IReadOnlyDictionary<string, Amount> Amounts { get; init; } = new Dictionary<string, Amount>();

    /// <summary>The conditions that <see cref="AbilityDefinition.StoppedBy"/> can name, such as a silence.</summary>
    public IReadOnlyList<ConditionKind> Conditions { get; init; } = [];

    /// <summary>The numbers of the game's own for which it asks with <see cref="AbilityNumber"/>, beside <see cref="AbilityNumbers"/>, so that <see cref="ChangeAbilities"/> can name them in content.</summary>
    public IReadOnlyList<DefinitionId> Numbers { get; init; } = [];

    /// <summary>A weapon of somebody that strikes and its numbers, for a blow without harm of its own. The engine asks from 0, the one that
    /// strikes first, until there is none and the answer is null. <see cref="Items.Hands.TryFindWeapon"/> finds what is held. Without it, the blow has the
    /// numbers of <see cref="EntityDefinition.Weapon"/>.</summary>
    public Func<WorldView, EntityId, int, WeaponBlow?>? GetWeapon { get; init; }

    /// <summary>Changes what somebody creates with an ability, shots included, such as to give it their side.</summary>
    public Func<WorldView, EntityId, NewEntity, NewEntity>? ChangeCreated { get; init; }

    /// <summary>Where the shots of somebody begin that have no attachment point, or null for a little below the eyes.</summary>
    public Func<WorldView, EntityId, Vector3>? GetShotStart { get; init; }

    /// <summary>Which of two items of a kind is used first, below 0 for the first of them, or null for <see cref="ItemChoice.Compare"/>. The same state has to give the same
    /// order.</summary>
    public Func<WorldView, ItemChoice, ItemChoice, int>? CompareItems { get; init; }

    /// <summary>The things that commands in an ability can name.</summary>
    public Levels? Levels { get; init; }

    /// <summary>How much farther than at the order a target may be at the effect, in metres, for an ability without <see cref="AbilityRange.Spare"/>.</summary>
    public float SpareRange { get; init; } = 0.8f;

    /// <summary>What is added to <see cref="SpareRange"/>, as a share of the range, such as 0.1 for a tenth of it.</summary>
    public float SpareShare { get; init; }

    /// <summary>What counts for an ability without <see cref="AbilityRange.SettlesAt"/>, from 0 to 1.</summary>
    public float SettlesAt { get; init; } = 1;

    /// <summary>What counts for an ability without <see cref="AbilityDefinition.MoveEndsUntil"/>, from 0 to 1.</summary>
    public float MoveEndsUntil { get; init; } = 1;

    /// <summary>The least share of its cost and its cooldown that an ability keeps, whatever makes it cheaper.</summary>
    public double LeastShare { get; init; } = 0.2;

    /// <summary>How long an order with <see cref="UseAbility.WaitsForPrice"/> waits until it looks again whether its user can pay, in seconds and above 0.</summary>
    public float PriceWaitSeconds { get; init; } = 1;

    /// <summary>The folder of the abilities.</summary>
    public string Folder { get; init; } = "abilities";
}

/// <summary>What somebody strikes with.</summary>
/// <param name="Weapon">The weapon in hand, or the default for none.</param>
/// <param name="Numbers">Its numbers.</param>
public readonly record struct WeaponBlow(EntityId Weapon, BlowNumbers Numbers);
