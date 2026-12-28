// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Text.Json.Serialization;
using Ore.Content;
using Ore.Navigation;
using Ore.Physics;
using Ore.Physics.Shapes;
using Ore.Simulation;
using Ore.Simulation.Actors;
using Ore.Simulation.Combat;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.AI.Tests;

public sealed partial class AwarenessTests
{
    private sealed record Ear : RuleParameters;

    private sealed class EarRule(List<string> told, List<EntityId> bodies)
        : Rule<Ear>, IReactTo<Noticed>, IReactTo<LostSightOf>, IReactTo<Forgotten>
    {
        private readonly List<string> _told = told;
        private readonly List<EntityId> _bodies = bodies;

        public void React(RuleContext rule, in Noticed happened) =>
            _told.Add($"{Name(rule.Owner)} noticed {Name(happened.Other)} by {happened.How} at {happened.Place.Position.Z}{(happened.IsSeen ? ", seen" : "")}");

        public void React(RuleContext rule, in LostSightOf happened) =>
            _told.Add($"{Name(rule.Owner)} lost sight of {Name(happened.Other)} at {happened.Place.Position.Z}");

        public void React(RuleContext rule, in Forgotten happened) =>
            _told.Add($"{Name(rule.Owner)} forgot {Name(happened.Other)} at {happened.Place.Position.Z}");

        private string Name(EntityId who) => who == default ? "nobody" : $"{_bodies.IndexOf(who)}";
    }

    // Tells its owner about somebody or a place, and ends.
    private sealed record Rumor(EntityId Other, DefinitionId How) : RuleParameters
    {
        public NavigationPlace? Place { get; init; }
    }

    private sealed class RumorRule(Awareness awareness) : Rule<Rumor>, IReactTo<Attached>
    {
        private readonly Awareness _awareness = awareness;

        public void React(RuleContext rule, in Attached happened)
        {
            Rumor rumor = Parameters(rule);
            _awareness.Notice(rule, rule.Owner, rumor.Other, rumor.How, place: rumor.Place);
            rule.End();
        }
    }

    private sealed record Killer : RuleParameters;

    private sealed class KillerRule(Life life) : Rule<Killer>, IReactTo<Noticed>
    {
        private readonly Life _life = life;

        public void React(RuleContext rule, in Noticed happened) => rule.Request(_life.Harm, new Harm(happened.Other, 200)).MayBeRefused();
    }

    private sealed record TakesAlong(IReadOnlyList<EntityId> Others) : RuleParameters;

    private sealed class TakesAlongRule : Rule<TakesAlong>, IReactTo<Noticed>
    {
        public void React(RuleContext rule, in Noticed happened)
        {
            foreach (EntityId other in Parameters(rule).Others)
            {
                rule.Remove(other);
            }
        }
    }

    // Removes somebody from the world when its owner forgets anybody.
    private sealed record Remover(EntityId Who) : RuleParameters;

    private sealed class RemoverRule : Rule<Remover>, IReactTo<Forgotten>
    {
        public void React(RuleContext rule, in Forgotten happened) => rule.Remove(Parameters(rule).Who);
    }

    private sealed record Nose : RuleParameters;

    private sealed class NoseRule(List<string> told, List<EntityId> bodies) : Rule<Nose>, IReactTo<NearnessChanged>
    {
        private readonly List<string> _told = told;
        private readonly List<EntityId> _bodies = bodies;

        public void React(RuleContext rule, in NearnessChanged happened) =>
            _told.Add($"{_bodies.IndexOf(happened.Other)} is {(happened.IsNear ? "near" : "far")}");
    }

    private sealed record Wary : RuleParameters;

    private enum WaryTimer
    {
        Look,
    }

    // Notices somebody who was in view for one and a half seconds in all.
    private sealed class WaryRule(Awareness awareness) : Rule<Wary, float>, IReactTo<Attached>, IReactToTimer<WaryTimer>
    {
        private readonly Awareness _awareness = awareness;

        public void React(RuleContext rule, in Attached happened) => rule.StartTimer(WaryTimer.Look, 0.1f, repeat: true);

        public void ReactToTimer(RuleContext rule, WaryTimer timer, int times)
        {
            List<EntityId> near = [];
            rule.World.FindNear(rule.World.GetPlace(rule.Owner).Position, 10, near);
            foreach (EntityId other in near)
            {
                if (other != rule.Owner && Awareness.IsInRange(rule.World, rule.Owner, other, 10)
                    && Awareness.IsInView(rule.World, rule.Owner, other, 2) && rule.World.IsClear(rule.Owner, other))
                {
                    SetState(rule, State(rule) + 0.1f);
                    if (State(rule) > 1.45f)
                    {
                        _awareness.Notice(rule, rule.Owner, other, new DefinitionId("meter"));
                        rule.End();
                    }
                }
            }
        }
    }

    [JsonSerializable(typeof(float))]
    private sealed partial class WaryForms : JsonSerializerContext;

    private sealed class Full : Value<FullLife>
    {
        protected override void Describe(in FullLife question, QuestionScope scope) => scope.AddTarget(question.Of);

        protected override double GetBase(in FullLife question, WorldView world) => 100;
    }

    // Hides everything on its other side.
    private sealed class Wall : ISolidGround
    {
        public float? Z { get; set; }

        public bool IsClear(Vector3 start, Vector3 target) => Z is not { } z || (start.Z < z) == (target.Z < z);

        public bool TryFindGround(Vector3 point, float reach, out GroundHit ground) => throw new NotSupportedException();

        public bool SweepSphere(Vector3 start, Vector3 displacement, float radius, out SolidHit hit)
        {
            bool strikes = !IsClear(start, start + displacement);
            hit = strikes ? new(0, (Z!.Value - start.Z) / displacement.Z, new(0, 0, -MathF.Sign(displacement.Z))) : default;
            return strikes;
        }
    }
}
