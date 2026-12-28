// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <summary>A claim that a rule asks for. A rule has at most one of a kind on one entity, so one that needs more room says so in
/// the value.</summary>
/// <remarks>The value of a <see cref="ClaimKind{T}"/> is kept inside, so a claim allocates nothing. That makes it larger than the usual
/// small struct, so the engine passes it by reference where it goes on.</remarks>
public readonly record struct Claim
{
    internal Claim(ClaimKind kind, EntityId target, int priority, ClaimValue value)
    {
        Kind = kind;
        Target = target;
        Priority = priority;
        Value = value;
    }

    /// <summary>What is claimed of the target, or null for the default, which is no claim.</summary>
    public ClaimKind Kind { get; }

    /// <summary>On whom or what it is held.</summary>
    public EntityId Target { get; }

    /// <summary>In an exclusive kind the higher one wins, and at equal priority the present holder.</summary>
    public int Priority { get; }

    internal ClaimValue Value { get; }

    /// <summary>Whether the other claims the same, with the same value.</summary>
    public bool Equals(Claim other) =>
        Kind == other.Kind && Target == other.Target && Priority == other.Priority && (Kind is null || Kind.ValuesEqual(Value, other.Value));

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(Kind, Target, Priority);
}

/// <summary>The value of a claim, written into its bytes.</summary>
[StructLayout(LayoutKind.Sequential, Size = MostBytes)]
internal readonly struct ClaimValue
{
    internal const int MostBytes = 16;

    internal static ClaimValue Of<T>(T value)
        where T : unmanaged
    {
        ClaimValue bytes = default;
        Unsafe.WriteUnaligned(ref Unsafe.As<ClaimValue, byte>(ref bytes), value);
        return bytes;
    }

    internal T Read<T>()
        where T : unmanaged =>
        Unsafe.ReadUnaligned<T>(ref Unsafe.As<ClaimValue, byte>(ref Unsafe.AsRef(in this)));
}

/// <summary>A claim as others see it.</summary>
/// <param name="Rule">The use of a rule that holds it.</param>
/// <param name="Owner">What that rule is attached to.</param>
/// <param name="Priority">Its priority.</param>
public readonly record struct HeldClaim(EntityId Rule, EntityId Owner, int Priority)
{
    internal long Order { get; init; }
}

/// <summary>Somebody is about to claim something, with the rule that they attach or later. A rule refuses it through
/// <see cref="IRefuse{TRequest}"/>, such as for somebody who cannot be stunned.</summary>
/// <param name="Claim">The claim.</param>
/// <param name="Owner">What the rule that wants it is attached to.</param>
/// <param name="Source">Who does it, or the default for nobody.</param>
public readonly record struct Claiming(Claim Claim, EntityId Owner, EntityId Source);

/// <summary>All that was asked for is claimed.</summary>
public readonly record struct Claimed;
