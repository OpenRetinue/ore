// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Simulation.Rules;
using Ore.Simulation.State;
using Ore.Simulation.Volumes;

namespace Ore.Simulation.Things.Moving;

internal sealed class BlocksRule(Mechanisms mechanisms) : Rule<Blocks>, IBlock
{
    private readonly Mechanisms _mechanisms = mechanisms;

    protected internal override Lifetime? GetLifetime(Blocks parameters) => Lifetime.UntilRemoved;

    protected internal override string? FindFault(Blocks parameters) =>
        parameters.In is [] ? "it closes the way in no position"
            : parameters.Size is { } size && !(size.X > 0 && size.Y > 0 && size.Z > 0 && float.IsFinite(size.X + size.Y + size.Z)) ? "each number of 'size' is above 0"
            : null;

    /// <summary>What is wrong with it on a volume or on a body.</summary>
    internal static string? FindFaultOn(Blocks parameters, bool isVolume) =>
        isVolume ? parameters.Size is null ? null : "a volume closes its own box, so 'size' is only for a body"
            : parameters.Shots is null ? null : "a shot strikes the body itself, so 'shots' is only for a volume";

    protected internal override Refusal? Check(Blocks parameters, EntityId owner, WorldView world) =>
        !world.IsVolume(owner) && !world.TryGetBody(owner, out _) ? Refusal.Mistake("only a volume or a body closes the way")
            : FindFaultOn(parameters, world.IsVolume(owner)) is { } fault ? Refusal.Mistake(fault)
            : null;

    public Blocking GetBlocking(RuleAnswer rule)
    {
        Blocks blocks = Parameters(rule);
        if ((blocks.In is { } closed && !_mechanisms.IsIn(rule.World, rule.Owner, closed))
            || HidingRules.IsInNobodysWay(rule.World, rule.Owner))
        {
            return Blocking.None;
        }
        bool isVolume = rule.World.IsVolume(rule.Owner);
        bool hides = blocks.Sight ?? isVolume;
        bool stopsShots = blocks.Shots ?? (hides && isVolume);
        return (blocks.Ground ? Blocking.Ground : Blocking.None) | (hides ? Blocking.Sight : Blocking.None) | (stopsShots ? Blocking.Shots : Blocking.None);
    }

    public Vector3? GetSize(RuleAnswer rule) => Parameters(rule).Size;
}
