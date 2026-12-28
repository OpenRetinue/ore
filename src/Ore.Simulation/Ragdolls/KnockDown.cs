// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Simulation.Commands;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;

namespace Ore.Simulation.Ragdolls;

/// <summary>The setup call for scenes that knock somebody down.</summary>
public static class KnockDown
{
    private const float UsualMeters = 1;
    private const float UsualSeconds = 0.4f;
    private const float UsualDownSeconds = 2;
    private const double LeastSeconds = 0.01;

    // Below that nobody is thrown, and they fall where they stand.
    private const float LeastMeters = 0.01f;

    /// <summary>Gives the steps of a scene the command <c>knock_down</c>: somebody is thrown away from a place and falls limp, as with <see cref="Ragdoll"/>, whatever they resist, and stands up again.
    /// It harms nobody.</summary>
    /// <param name="setup">The game, after <see cref="RagdollRules.AddRagdolls"/>.</param>
    /// <param name="condition">The name of the condition of the game in which they are meanwhile, such as stunned. It is one that holds its target.</param>
    /// <exception cref="InvalidOperationException">The game has no ragdolls yet.</exception>
    /// <exception cref="ArgumentException">The game has no such condition that holds somebody, or the command is there already.</exception>
    public static void AddKnockDown(this GameSetup setup, string condition)
    {
        ArgumentNullException.ThrowIfNull(setup);
        if (setup.Skeletons is null)
        {
            throw new InvalidOperationException("The ragdolls are added before what knocks somebody down.");
        }
        if (!setup.Rules.Conditions.HoldsTarget(condition))
        {
            throw new ArgumentException($"The game has no condition '{condition}' that holds somebody.", nameof(condition));
        }
        ThrowBonesOperation throwBones = new();
        setup.Rules.AddOperation("ragdolls:throw-bones", throwBones);
        setup.Commands.Add(
            "knock_down",
            [CommandParameter.Actor("who"), CommandParameter.Place("from"), CommandParameter.Formula("metres", least: 0).AsOptional(), CommandParameter.Formula("height", least: 0).AsOptional(),
                CommandParameter.Formula("seconds", LeastSeconds).AsOptional(), CommandParameter.Formula("downSeconds", LeastSeconds).AsOptional()],
            (rule, call, giver) => Start(rule, call, giver, condition, throwBones),
            limit: 30,
            static read => read.ContainsKey("height") && read.ContainsKey("seconds") ? "it has 'height' or 'seconds', since how high they fly decides how long" : null);
        setup.Commands.KeepForScenes("knock_down");
    }

    private static void Start(RuleContext rule, CommandCall call, ICommandGiver giver, string condition, ThrowBonesOperation throwBones)
    {
        EntityId who = call["who"];
        float meters = call.Has("metres") ? call.GetNumber("metres") : UsualMeters;
        float? height = call.Has("height") ? call.GetNumber("height") : null;
        float seconds = height is { } up ? MathF.Max((float)LeastSeconds, rule.World.GetSecondsOfThrow(who, up)) : call.Has("seconds") ? call.GetNumber("seconds") : UsualSeconds;
        float direction = rule.World.TryGetPlace(who, out _) ? FindDirection(rule.World, who, OrderCommands.FindPlace(call, "from").Position) : 0;
        LimpThrow away = new(direction, meters, seconds) { Height = height };
        rule.Request(throwBones, new ThrowBones(who, away)).MayBeRefused();
        RuleParameters? flight = height > 0 ? rule.World.FindThrowUp(who, direction, meters, seconds, height.Value) : null;
        flight ??= meters >= LeastMeters ? new Fling(direction, meters, seconds) : null;
        if (flight is not null)
        {
            // Of a body with bones they take it over.
            rule.Attach(new Attach(who, flight) { Lasts = Lasts.ByItself }, out _).IfRefused(giver, static (rule, why, giver) => giver.ReportOne(rule, why));
        }
        Limp limp = new(condition, null, new Ragdoll { Condition = condition }.SettleSeconds)
        {
            Away = away,
            EndsAfterSeconds = seconds + (call.Has("downSeconds") ? call.GetNumber("downSeconds") : UsualDownSeconds),
        };
        giver.FollowRule(rule, new Attach(who, limp));
    }

    // Away from the place, or backwards for whoever stands at it.
    private static float FindDirection(WorldView world, EntityId who, Vector3 from)
    {
        const float SamePlace = 0.01f;
        Vector3 way = (world.GetPlace(who).Position - from) with { Y = 0 };
        return way.Length() > SamePlace ? MathF.Atan2(way.X, way.Z) : world.GetFacing(who) + MathF.PI;
    }
}
