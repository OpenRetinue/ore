// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Runtime.InteropServices;
using Ore.Narrative.Scenes.Planning;
using Ore.Simulation;
using Ore.Simulation.Commands;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Narrative.Scenes.Running;

/// <summary>A rule that lasts with a scene at work, since a step has attached it or begun it by a command such as <c>hide</c>.</summary>
/// <param name="Step">The place of the step.</param>
/// <param name="Rule">The rule. It may have ended.</param>
internal readonly record struct SceneGift(string Step, WeakId Rule);

/// <summary>A step begins something that lasts with the scene.</summary>
internal readonly record struct KeepGift(EntityId Run, string Step, EntityId Rule);

/// <summary>Keeps what lasts with a scene, and forgets what has ended.</summary>
[NoAllocation]
internal sealed class KeepGiftOperation(ListKind<SceneGift> gifts) : PlainOperation<KeepGift>
{
    private readonly ListKind<SceneGift> _gifts = gifts;

    protected override void Describe(in KeepGift request, OperationScope scope)
    {
        scope.AddTarget(request.Run);
        scope.AllowChange(request.Run, _gifts);
    }

    protected override void Apply(in KeepGift request, in KeepGift outcome, OperationChanges changes)
    {
        List<SceneGift> gifts = SceneLists.Of(changes.World).Gifts;
        changes.World.GetList(outcome.Run, _gifts, gifts);
        for (int index = gifts.Count - 1; index >= 0; index--)
        {
            if (!changes.World.TryResolve(gifts[index].Rule, out _))
            {
                gifts.RemoveAt(index);
            }
        }
        gifts.Add(new(outcome.Step, new WeakId(outcome.Rule)));
        changes.SetList<SceneGift>(outcome.Run, _gifts, CollectionsMarshal.AsSpan(gifts));
    }
}

/// <summary>Begins once more what the command of a step had begun that lasts with its scene. Whatever else the command does is not waited for.</summary>
internal sealed class GiftGiver(LevelScenes scenes, EntityId run, PlannedStep step) : ICommandGiver
{
    public void Follow<TOutcome>(Request<TOutcome> request)
        where TOutcome : struct => request.MayBeRefused();

    public void FollowRule(RuleContext rule, in Attach attach)
    {
    }

    public Attach MakeLasting(RuleContext rule, in Attach attach) => LevelScenes.BindToScene(rule.World, run, step, attach);

    public void HearOfLasting(RuleContext rule, EntityId lasting) => rule.Request(scenes.KeepGift, new KeepGift(run, step.Place, lasting));

    public void ReportOne(RuleContext rule, Refusal why)
    {
    }
}
