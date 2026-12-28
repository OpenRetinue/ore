// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Physics.Ragdolls;
using Ore.Simulation.Combat;
using Ore.Simulation.Facts;
using Ore.Simulation.Ragdolls;
using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <content>The living who fight the lift that holds them.</content>
internal sealed partial class FallRunner
{
    // After the pose of the body was read.
    [NoAllocation]
    private Fall AdvanceStruggle(in Fall fall)
    {
        // A throw holds the bone too, and nobody fights that.
        if (!_runner.TryFindAloft(fall.Body, out _) || !TryFindLimp(fall.Body, out EntityId use) || LimpOf(use).Struggles is not { } struggles)
        {
            Relax(fall);
            return fall;
        }
        float strength;
        try
        {
            strength = Evaluate(struggles, fall.Body, use);
        }
        catch (Exception error)
        {
            Relax(fall);
            _runner.Report(RagdollRule.Name, use, error);
            return fall with { Struggle = null };
        }
        if (!(strength > 0))
        {
            Relax(fall);
            return fall;
        }
        Span<JointDrive> drives = stackalloc JointDrive[RagdollMotion.MostBones];
        double seconds = (_runner.Tick - struggles.SinceTick) / (double)_runner.TicksPerSecond;
        fall.Struggle!.Read(fall.Body.Serial, seconds, MathF.Min(strength, 1), _fallPose, fall.HeldBone, drives);
        _ragdolls!.Drive(fall.Handle, drives[..fall.Bones]);
        return fall;
    }

    [NoAllocation]
    private void Relax(in Fall fall)
    {
        if (fall.Struggle is not null)
        {
            _ragdolls!.Drive(fall.Handle, []);
        }
    }

    [NoAllocation]
    private float Evaluate(LimpStruggle struggles, EntityId body, EntityId use)
    {
        FactNames names = _schema.Falls!.Names;
        FactScope scope = FactScope.Rent(names, _runner.View, FactNames.Owner, body, CombatRules.Source, _runner.SourceOf(use));
        (scope.MayLack, scope.Rule) = (CombatRules.Source, use);
        try
        {
            return struggles.Strength.Evaluate(scope);
        }
        finally
        {
            scope.Return();
        }
    }
}
