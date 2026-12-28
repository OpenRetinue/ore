// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Actors;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Amounts;

/// <summary>Slows time for the whole world as long as it lasts, such as a spell in a status, or the slow motion of a player that a party pays for.
/// <see cref="WorldView.GetTimeScale"/> tells the slowest of all, and the host runs the world at it. Content calls it <c>ore:slow-time</c>.</summary>
/// <remarks>It changes nothing in a step, only how many of them the host takes in a second. While its owner is away it does not count and costs nothing.</remarks>
public sealed record SlowTime : RuleParameters
{
    /// <summary>The share of its speed that time has left, above 0 and at most 1.</summary>
    public required float Scale { get; init; }

    /// <summary>What it costs its owner for each second of the world, by the names of the amounts. It is paid in advance for each tenth of a second, all or nothing, and it ends as
    /// <see cref="EndReason.Failed"/> when they cannot pay.</summary>
    public IReadOnlyDictionary<string, float> Costs { get; init; } = new Dictionary<string, float>();

    /// <summary>How much of an amount has to be there for it to begin. Without it that is what a second costs.</summary>
    public IReadOnlyDictionary<string, float> Needs { get; init; } = new Dictionary<string, float>();
}

internal enum SlowTimeTimer
{
    Pay,
}

internal sealed class SlowTimeRule(ClaimKind<float> timeScale, Func<GameAmounts?> amounts) : Rule<SlowTime>, IReactTo<Attached>, IReactToTimer<SlowTimeTimer>
{
    public const string Name = "ore:slow-time";

    private const double SecondsToPay = 0.1;

    private readonly ClaimKind<float> _timeScale = timeScale;
    private readonly Func<GameAmounts?> _amounts = amounts;

    [IgnoreAllocation]
    protected internal override string? FindFault(SlowTime parameters) =>
        !(parameters.Scale is > 0 and <= 1) ? "'scale' is above 0 and at most 1"
        : parameters.Costs.Keys.Concat(parameters.Needs.Keys).FirstOrDefault(name => Find(name) is null) is { } unknown ? $"there is no amount '{unknown}'"
        : parameters.Costs.Values.Concat(parameters.Needs.Values).Any(static one => !(one >= 0 && float.IsFinite(one))) ? "'costs' and 'needs' are 0 or more, and finite"
        : null;

    // Once for each time that somebody slows time.
    [IgnoreAllocation]
    protected internal override Refusal? Check(SlowTime parameters, EntityId owner, WorldView world)
    {
        foreach (string name in parameters.Costs.Keys.Union(parameters.Needs.Keys, StringComparer.OrdinalIgnoreCase))
        {
            float least = parameters.Needs.TryGetValue(name, out float needed) ? needed : parameters.Costs.GetValueOrDefault(name);
            if (PayAmountsOperation.CheckThatEnough(world, owner, Find(name)!, least) is { } refusal)
            {
                return refusal;
            }
        }
        return null;
    }

    public void React(RuleContext rule, in Attached happened)
    {
        rule.Claim(_timeScale.On(rule.World.Entity, Parameters(rule).Scale));
        if (Parameters(rule).Costs.Count > 0)
        {
            Pay(rule, times: 1);
            rule.StartTimer(SlowTimeTimer.Pay, (float)SecondsOf(rule.World), repeat: true);
        }
    }

    public void ReactToTimer(RuleContext rule, SlowTimeTimer timer, int times) => Pay(rule, times);

    // Ten times a second at most, while somebody pays.
    [IgnoreAllocation]
    private void Pay(RuleContext rule, int times)
    {
        double seconds = SecondsOf(rule.World) * times;
        AmountCost[] costs = [.. Parameters(rule).Costs.Select(cost => new AmountCost(Find(cost.Key)!, cost.Value * seconds))];
        rule.Request(_amounts()!.Pay, new PayAmounts(rule.Owner, costs)).IfRefused(static (rule, why) => rule.Fail(why));
    }

    // A timer that repeats needs a tick at least.
    private static double SecondsOf(WorldView world) => Math.Max(SecondsToPay, 1.0 / world.TicksPerSecond);

    private Amount? Find(string name) => _amounts()?.ByName.GetValueOrDefault(name);
}
