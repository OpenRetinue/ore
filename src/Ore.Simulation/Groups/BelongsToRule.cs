// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Definitions;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Groups;

internal sealed class BelongsToRule(EntityDefinitions definitions) : Rule<BelongsTo>, IReactTo<Attached>, IReactTo<Awoke>, IReactTo<MemberLeft>
{
    private readonly EntityDefinitions _definitions = definitions;

    protected internal override Lifetime? GetLifetime(BelongsTo parameters) => Lifetime.UntilRemoved;

    // For whoever got it from a nest and is made again without it.
    protected internal override bool IsLasting(BelongsTo parameters) => true;

    protected internal override StackId? GetStack(BelongsTo parameters) => new("groups:belongs");

    protected internal override StackAnswer Meet(PresentRule present, in ArrivingRule<BelongsTo> arriving) => StackAnswer.Replace;

    protected internal override Refusal? Check(BelongsTo parameters, EntityId owner, WorldView world) =>
        world.IsGroup(owner) || world.IsWorld(owner) ? Refusal.Mistake("a group and the world are no members") : null;

    public void React(RuleContext rule, in Attached happened) => Join(rule);

    // Whoever is made again from a record hears only this, and is in no group.
    public void React(RuleContext rule, in Awoke happened)
    {
        if (!rule.World.TryGetGroup(rule.Owner, out _))
        {
            Join(rule);
        }
    }

    // Once for each who comes.
    [IgnoreAllocation]
    private void Join(RuleContext rule)
    {
        BelongsTo parameters = Parameters(rule);
        if (!rule.World.TryFind(parameters.To, out EntityId group))
        {
            group = rule.Create(_definitions.Make(parameters.What.Definition) with { Name = parameters.To }, Lasts.ByItself);
        }
        else if (!rule.World.IsGroup(group))
        {
            rule.Warn($"'{parameters.To}' is no group, so nobody belongs to it.");
            return;
        }
        rule.Attach(new Attach(rule.Owner, new Member(group)), out _).MayBeRefused();
    }

    public void React(RuleContext rule, in MemberLeft happened)
    {
        if (happened.Who == rule.Owner
            && !(rule.World.TryGetGroup(rule.Owner, out EntityId group) && rule.World.TryGetName(group, out DefinitionId name) && name == Parameters(rule).To))
        {
            rule.End();
        }
    }
}
