// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <summary>A kind of claim that rules can hold on entities. An entity has the condition of that name from the first claim to the
/// last, such as being stunned.</summary>
public abstract class ClaimKind
{
    private protected ClaimKind(string name, int index, ClaimOptions options, LinkKind target, FlagKind told)
    {
        Name = name;
        Index = index;
        Options = options;
        Target = target;
        Told = told;
    }

    /// <summary>The name in messages and in a save, unique among the claims.</summary>
    public string Name { get; }

    internal int Index { get; }

    internal ClaimOptions Options { get; }

    /// <summary>From a claim to what it is held on.</summary>
    internal LinkKind Target { get; }

    /// <summary>Marks what was told that the condition began, and not that it ended.</summary>
    internal FlagKind Told { get; }

    /// <summary>Whether a claim counts while the rule that holds it sleeps for such reasons. A hold always does while its own rule
    /// is held, or two who hold each other would wake each other for ever.</summary>
    internal bool CountsDuring(SleepReasons reasons) =>
        reasons == SleepReasons.None
            || (reasons == SleepReasons.OwnerHeld && (Options.StaysWhileHeld || Options.HoldsTarget));

    internal abstract ClaimIndex CreateIndex();

    internal virtual bool HasValue(EntityStore store, EntityId claim) => true;

    /// <summary>Why a value does not fit beside the others, or null.</summary>
    /// <param name="present">All that are held of this kind.</param>
    /// <param name="givesWay">Whether the claims of the first rule do not count against the second.</param>
    /// <param name="use">The rule that asks for it.</param>
    /// <param name="claim">What it asks for.</param>
    /// <param name="world">Reads the state.</param>
    internal virtual Refusal? CheckFit(ClaimIndex present, Func<EntityId, EntityId, bool> givesWay, EntityId use, in Claim claim, WorldView world) => null;

    internal virtual bool ValuesEqual(ClaimValue left, ClaimValue right) => true;

    internal virtual void GiveValueTo(EntityStore store, EntityId claim, in Claim value)
    {
    }

    /// <summary>The same claim again, with the value that is stored.</summary>
    internal abstract Claim Read(EntityStore store, EntityId claim, EntityId target, int priority);

    /// <summary>The <see cref="Name"/>.</summary>
    public override string ToString() => Name;
}

/// <summary>A kind of claim without a value.</summary>
public sealed class ConditionKind : ClaimKind
{
    internal ConditionKind(string name, int index, ClaimOptions options, LinkKind target, FlagKind told)
        : base(name, index, options, target, told)
    {
    }

    /// <summary>A claim of this kind, for <see cref="RuleContext.Claim"/> or <see cref="Rule{TParameters}.GetClaims"/>.</summary>
    /// <param name="target">What to claim.</param>
    /// <param name="priority">In an exclusive kind the higher one wins, and at equal priority the present holder.</param>
    public Claim On(EntityId target, int priority = 0) => new(this, target, priority, default);

    internal override ClaimIndex CreateIndex() => new();

    internal override Claim Read(EntityStore store, EntityId claim, EntityId target, int priority) => On(target, priority);
}

/// <summary>A kind of claim with a value, such as the direction and the width of a place around its target.</summary>
/// <remarks>The value is kept inside each claim, so it has at most 16 bytes and holds no reference.</remarks>
public sealed class ClaimKind<T> : ClaimKind
    where T : unmanaged
{
    private readonly ClaimFit<T>? _fit;

    internal ClaimKind(
        string name, int index, ClaimOptions options, LinkKind target, FlagKind told, StateKind<T> value, ClaimFit<T>? fit)
        : base(name, index, options, target, told)
    {
        if (Unsafe.SizeOf<T>() > ClaimValue.MostBytes)
        {
            throw new ArgumentException(
                $"The value of the claim '{name}' has {Unsafe.SizeOf<T>()} bytes, and a claim keeps at most {ClaimValue.MostBytes}.", nameof(value));
        }
        Value = value;
        _fit = fit;
    }

    internal StateKind<T> Value { get; }

    /// <inheritdoc cref="ConditionKind.On"/>
    /// <param name="target"><inheritdoc cref="ConditionKind.On" path="/param[@name='target']/node()"/></param>
    /// <param name="value">The value, which anybody can read.</param>
    /// <param name="priority"><inheritdoc cref="ConditionKind.On" path="/param[@name='priority']/node()"/></param>
    public Claim On(EntityId target, T value, int priority = 0) => new(this, target, priority, ClaimValue.Of(value));

    internal override ClaimIndex CreateIndex() => new ClaimIndex<T>(Value);

    internal override bool HasValue(EntityStore store, EntityId claim) => store.Has(claim, Value);

    internal override Claim Read(EntityStore store, EntityId claim, EntityId target, int priority) =>
        On(target, store.Get(claim, Value), priority);

    internal override bool ValuesEqual(ClaimValue left, ClaimValue right) =>
        EqualityComparer<T>.Default.Equals(left.Read<T>(), right.Read<T>());

    internal override void GiveValueTo(EntityStore store, EntityId claim, in Claim value) => store.Set(claim, Value, value.Value.Read<T>());

    internal override Refusal? CheckFit(ClaimIndex present, Func<EntityId, EntityId, bool> givesWay, EntityId use, in Claim claim, WorldView world)
    {
        if (_fit is null)
        {
            return null;
        }
        ReadOnlySpan<HeldClaim> held = present.Of(claim.Target);
        ReadOnlySpan<T> values = ((ClaimIndex<T>)present).ValuesOf(claim.Target);
        using RentedList<T> others = new();
        for (int index = 0; index < held.Length; index++)
        {
            if (held[index].Rule != use && !givesWay(held[index].Rule, use))
            {
                others.List.Add(values[index]);
            }
        }
        return _fit.Check(claim.Target, CollectionsMarshal.AsSpan(others.List), claim.Value.Read<T>(), world);
    }
}
