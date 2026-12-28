// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Groups;

internal sealed class MemberRule : Rule<Member>
{
    private static readonly Refusal GroupGone = new("the group is gone") { Kind = new("ore:gone") };
    private static readonly Refusal MemberAlready = new("they are a member already") { Kind = new("ore:same-as-present") };

    public const string Name = "ore:member";

    protected internal override Lifetime? GetLifetime(Member parameters) => Lifetime.UntilRemoved;

    protected internal override StackId? GetStack(Member parameters) => new(Name);

    protected internal override Refusal? Check(Member parameters, EntityId owner, WorldView world) =>
        !world.Exists(parameters.Group) ? GroupGone
            : !world.IsGroup(parameters.Group) ? Refusal.Mistake("it is not a group")
            : world.IsGroup(owner) || world.IsWorld(owner) ? Refusal.Mistake("a group and the world are no members")
            : null;

    protected internal override StackAnswer Meet(PresentRule present, in ArrivingRule<Member> arriving) =>
        ((Member)present.Parameters).Group == arriving.Parameters.Group
            ? StackAnswer.KeepPresent(MemberAlready)
            : StackAnswer.Replace;
}
