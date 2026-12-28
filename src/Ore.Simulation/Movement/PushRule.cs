// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Navigation;
using Ore.Simulation.Rules;

namespace Ore.Simulation.Movement;

internal sealed class PushRule(ConditionsByName conditions) : Rule<Push>, IReactTo<Attached>
{
    public const string Name = "ore:push";

    // In metres. Below it, a push has no direction or goes nowhere.
    private const float Least = 0.001f;

    private readonly ConditionsByName _conditions = conditions;
    private readonly PushResistanceValue _resistance = new();

    protected internal override string? FindFault(Push parameters) => _conditions.FindFault(parameters.StoppedBy)
        ?? (parameters.NearEnough >= 0 && float.IsFinite(parameters.NearEnough) ? null : "A pull ends 0 or more metres from the place.")
        ?? (parameters.Faces is { } faces && !BodyBounds.IsFinite(faces.Position) ? "A place to look at is finite." : null)
        ?? (!(parameters.NearerThan >= 0 && float.IsFinite(parameters.NearerThan)) || !float.IsFinite(parameters.Along ?? 0) ? "'nearerThan' is 0 or more metres, and 'along' a finite angle."
            : parameters.NearerThan > 0 && parameters.Along is null ? "'nearerThan' needs 'along'."
            : parameters.IsPull && parameters.Along is not null ? "A pull goes towards its place, so it has no 'along'."
            : null);

    public void React(RuleContext rule, in Attached happened)
    {
        if (DrawThrow(rule, Parameters(rule)) is { } thrown)
        {
            rule.Attach(new Attach(rule.Owner, thrown), out _).MayBeRefused();
        }
        rule.End();
    }

    // Once for each push, and the fling, or the fall of whoever is held in the air, is what is attached.
    [IgnoreAllocation]
    private RuleParameters? DrawThrow(RuleContext rule, Push push)
    {
        if (!rule.World.TryGetPlace(rule.Owner, out NavigationPlace stands))
        {
            return null;
        }
        Vector3 toPlace = (push.Place.Position - stands.Position) with { Y = 0 };
        float distance = toPlace.Length();
        float limit = push.IsPull ? distance - push.NearEnough : float.PositiveInfinity;
        bool goesAlong = push.Along is not null && distance < MathF.Max(push.NearerThan, Least);
        if ((distance < Least && !goesAlong) || limit < Least || push.Most < Least)
        {
            return null;
        }
        double resisted = rule.World.Get(_resistance, new PushResistance(rule.Owner, rule.Source, push.Kind));
        if (resisted > 0 && rule.Random.Chance(resisted))
        {
            return null;
        }
        float meters = push.Most > push.Least ? push.Least + ((push.Most - push.Least) * (float)rule.Random.NextDouble()) : push.Least;
        meters = MathF.Min(meters, limit);
        if (meters < Least)
        {
            return null;
        }
        Vector3 way = goesAlong ? new(MathF.Sin(push.Along!.Value), 0, MathF.Cos(push.Along.Value)) : push.IsPull ? toPlace : -toPlace;
        Vector3? toFaced = push.Faces is { } faces ? faces.Position - stands.Position : null;
        float seconds = push.IsSecondsPerMeter ? push.Seconds * meters : push.Seconds;
        float? facing = toFaced is { } look && (look.X != 0 || look.Z != 0) ? MathF.Atan2(look.X, look.Z) : null;
        if (rule.World.IsAloft(rule.Owner))
        {
            foreach (ClaimKind condition in _conditions.ListOf(push.StoppedBy))
            {
                if (rule.World.Has(rule.Owner, condition))
                {
                    return null;
                }
            }
            return rule.World.FindThrowFromTheAir(rule.Owner, Vector3.Normalize(way), meters, seconds, facing);
        }
        return new Fling(MathF.Atan2(way.X, way.Z), meters, seconds)
        {
            IsEven = push.IsEven,
            Facing = facing,
            FallsOverEdges = push.FallsOverEdges,
            StoppedBy = push.StoppedBy,
        };
    }
}
