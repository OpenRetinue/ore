// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json.Serialization;
using Ore.Simulation.Actors;
using Ore.Simulation.Combat;
using Ore.Simulation.Movement;
using Ore.Simulation.Rules;

namespace Ore.Narrative.Tests.ProgrammingPages;

public sealed record Bleeding(double HarmPerSecond, float Seconds) : RuleParameters;

public readonly record struct BleedingState(int MoreWounds);

public enum BleedingTimer
{
    Beat,
}

public sealed class BleedingRule(Life life)
    : Rule<Bleeding, BleedingState>, IReactTo<Attached>, IReactToTimer<BleedingTimer>, IReactTo<Healed>, IContribute<MoveSpeed>
{
    private readonly Life _life = life;

    protected override float GetDuration(Bleeding parameters) => parameters.Seconds;

    protected override StackId? GetStack(Bleeding parameters) => new StackId("bleeding");

    protected override StackAnswer Meet(PresentRule present, in ArrivingRule<Bleeding> arriving)
    {
        present.TryGetState(out BleedingState state);
        return StackAnswer.Renew(Math.Max(present.TimeLeft, arriving.Duration)) with { State = new BleedingState(state.MoreWounds + 1) };
    }

    public void React(RuleContext rule, in Attached happened) => rule.StartTimer(BleedingTimer.Beat, 1, repeat: true);

    public void ReactToTimer(RuleContext rule, BleedingTimer timer, int times)
    {
        double harm = Parameters(rule).HarmPerSecond * (1 + State(rule).MoreWounds) * times;
        rule.Request(_life.Harm, new Harm(rule.Owner, harm) { Source = rule.Source }).MayBeRefused();
    }

    public void React(RuleContext rule, in Healed happened) => rule.End();

    public void Contribute(RuleAnswer rule, in MoveSpeed question, Role role, Contributions contributions) => contributions.Multiply(0.8);
}

[JsonSerializable(typeof(BleedingState))]
public sealed partial class MyGameForms : JsonSerializerContext;
