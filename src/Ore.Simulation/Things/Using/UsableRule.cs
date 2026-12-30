// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Facts;
using Ore.Simulation.Rules;
using Ore.Simulation.State;
using Ore.Simulation.Triggers;

namespace Ore.Simulation.Things.Using;

internal sealed class UsableRule(Mechanisms mechanisms, TellOperation<Signal> signals, Func<bool> hasClocks, FactNames? names)
    : Rule<Usable>, IReactTo<Used>
{
    private readonly Mechanisms _mechanisms = mechanisms;
    private readonly TellOperation<Signal> _signals = signals;
    private readonly Func<bool> _hasClocks = hasClocks;

    // Null if the game says itself what the needs read.
    private readonly FactNames? _names = names;

    protected internal override Lifetime? GetLifetime(Usable parameters) => Lifetime.UntilRemoved;

    protected internal override StackId? GetStack(Usable parameters) => new("things:usable");

    protected internal override StackAnswer Meet(PresentRule present, in ArrivingRule<Usable> arriving) =>
        StackAnswer.KeepPresent(Refusal.Mistake("it can be used already"));

    protected internal override string? FindFault(Usable parameters)
    {
        if (!(parameters.Reach > 0 && float.IsFinite(parameters.Reach)) || !(parameters.Seconds >= 0 && float.IsFinite(parameters.Seconds))
            || parameters.Times <= 0 || !(parameters.Cooldown is null or (> 0 and < float.PositiveInfinity)))
        {
            return "'reach', 'times' and 'cooldown' are above 0, and 'seconds' not below";
        }
        if (parameters.Cooldown is not null && !_hasClocks())
        {
            return "It has a 'cooldown', which needs the game to call AddClocks.";
        }
        if (parameters is { Boards: not null, StaysWithUser: true })
        {
            return "With 'boards' the user is on the platform, so it cannot have 'staysWithUser'.";
        }
        if (parameters is { Boards: not null, GathersAt.Count: > 0 })
        {
            return "With 'boards' the party gathers on the platform, so write 'gathersAt' in 'boards'.";
        }
        if (_names is { } names && FindOtherRole(parameters, names) is { } other)
        {
            return Nobody(other);
        }
        return null;
    }

    // Asked when content loads and when a thing is made.
    [IgnoreAllocation]
    private static string? FindOtherRole(Usable parameters, FactNames names) =>
        parameters.Needs.SelectMany(need => names.RolesIn(need.If)).Concat(parameters.Takes.SelectMany(cost => names.RolesIn(cost.Count))).FirstOrDefault(static role => role != Usables.User);

    // Text only for a fault in what the game asks for.
    [IgnoreAllocation]
    private static string Nobody(string role) => $"What it needs or takes reads the '{role}', and there is only the '{Usables.User}'.";

    protected internal override Refusal? Check(Usable parameters, EntityId owner, WorldView world) =>
        !world.IsVolume(owner) && !world.TryGetBody(owner, out _) ? Refusal.Mistake("only a body or a volume can be used") : null;

    public void React(RuleContext rule, in Used happened)
    {
        if (Parameters(rule).Cooldown is { } seconds)
        {
            Cooldowns.Begin(rule, rule.Owner, Usables.UseCooldown, seconds);
        }
        if (happened.Position is { } position)
        {
            rule.Request(_mechanisms.Move, new(rule.Owner, position));
        }
        rule.Request(_signals, new Signal(rule.Owner, happened.User));
    }
}
