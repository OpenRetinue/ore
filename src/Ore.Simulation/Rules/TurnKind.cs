// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <summary>A kind of work that can wait for a step or more, such as to decide what to do next. A rule asks for its turn with <see cref="RuleContext.TryTakeTurn"/>.</summary>
public sealed class TurnKind
{
    internal TurnKind(StateKind<TurnWait> waits, int index, int? least) => (Waits, Index, Least) = (waits, index, least);

    /// <summary>Of a use of a rule that waits. It has it only while it waits.</summary>
    internal StateKind<TurnWait> Waits { get; }

    internal int Index { get; }

    /// <summary>How many have their turn in a step at the least, or null for <see cref="TurnOptions.Least"/>.</summary>
    internal int? Least { get; }
}

/// <param name="Since">The tick in which it first asked.</param>
/// <param name="AskedAt">The tick in which it last asked. Whoever does not ask again no longer waits.</param>
internal readonly record struct TurnWait(long Since, long AskedAt);
