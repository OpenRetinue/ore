// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Navigation;
using Ore.Simulation.Commands;
using Ore.Simulation.Definitions;
using Ore.Simulation.Movement;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;

namespace Ore.Simulation.Orders;

/// <summary>The commands of content that give orders to actors or put them somewhere.</summary>
public static class OrderCommands
{
    // How far from its place somebody is put who has no room there.
    private const float PutWithin = 3;

    // The least that a formula for a speed in metres per second or for the seconds of a jump counts as, since neither can be 0.
    private const double Least = 0.01;

    // For whoever is to be somewhere in time in a game that does not say how fast they walk. Nobody needs more, so nobody hurries, and what rules multiply it by stays finite.
    private const float UnknownSpeed = 10_000;

    private const string Warp = "timeWarp";

    /// <summary>Adds commands for content: <c>walk {who} {to} {speed} {nearEnough} {seconds} {faces}</c>, which ends on arrival and needs no speed with <see cref="OrderOptions.GetSpeed"/> or with the seconds that it takes,
    /// <c>face {who} {at}</c>, which ends once they face it, <c>jump {who} {to} {seconds} {height} {windUpSeconds} {recoverySeconds}</c>, which ends with the landing or the recovery after it, <c>animate {who} {clip} {seconds} {times} {loops} {keepsPose} {startAt} {speed} {timeWarp} {hitAt}</c>,
    /// which is done when the clip is over, <c>put {who} {at}</c>, which has one or several stand there at once, <c>push {who} {from} {metres}</c> and <c>pull {who} {towards} {metres}</c>, which throw them along the ground with a <see cref="Push"/>,
    /// <c>lift {who} {height} {seconds}</c>, which holds them in the air with a <see cref="Lift"/>, <c>drop {who} {speed}</c>, which ends that with a <see cref="LetFall"/>, <c>carry {who} {to}</c>, which moves them there with <see cref="MoveLifted"/>, and
    /// <c>remove {who}</c>, which takes a person or a thing out of the world.</summary>
    /// <param name="setup">The game.</param>
    /// <param name="orders">The orders of the game.</param>
    /// <param name="pushKinds">The kinds of push that content can name, which the <see cref="PushResistance"/> of somebody can tell apart, or null for none.</param>
    /// <exception cref="ArgumentException">They are added already.</exception>
    public static void AddOrderCommands(this GameSetup setup, ActorOrders orders, IReadOnlyCollection<string>? pushKinds = null)
    {
        ArgumentNullException.ThrowIfNull(setup);
        ArgumentNullException.ThrowIfNull(orders);
        CommandParameter who = CommandParameter.Actor("who");
        CommandParameter at = CommandParameter.Place("at");
        CommandParameter to = CommandParameter.Place("to");
        CommandParameter speed = CommandParameter.Formula("speed", Least);
        setup.Rules.AddEngineRule("ore:turn-to", 1, new TurnToRule(orders.Line));
        setup.Rules.AddEngineRule("ore:jump-to", 1, new JumpToRule(orders.Line));
        setup.Rules.AddEngineRule("ore:jump-recovery", 1, new JumpRecoveryRule(orders));
        setup.Rules.AddAnimate(orders.Line);
        setup.Rules.AddEngineRule("ore:remove", 1, new RemoveRule());
        setup.Commands.Add(
            "walk",
            [who, to, speed.AsOptional(), CommandParameter.Number("nearEnough", least: 0).AsOptional(), CommandParameter.Formula("seconds", Least).AsOptional(), CommandParameter.Place("faces").AsOptional()],
            call => new Attach(call["who"], new MoveTo(MakeWalk(call, orders)) { NearEnough = call.Has("nearEnough") ? call.GetNumber("nearEnough") : 0 }),
            waits: true,
            findFault: read => (read.ContainsKey("speed"), read.ContainsKey("seconds")) switch
            {
                (true, true) => "'walk' has either 'speed' or 'seconds'.",
                (false, false) when orders.GetSpeed is null => "'walk' needs 'speed' or 'seconds'.",
                _ => null,
            });
        setup.Commands.AddMovement("walk", "who", "to", MovementKind.Walk);
        setup.Commands.Add(
            "jump",
            [who, to, CommandParameter.Formula("seconds", Least), CommandParameter.Formula("height", least: 0), CommandParameter.Formula("windUpSeconds", least: 0).AsOptional(), CommandParameter.Formula("recoverySeconds", least: 0).AsOptional()],
            static call => new Attach(call["who"], new JumpTo(new Jump(FindPlace(call, "to"), call.GetNumber("seconds"), call.GetNumber("height")))
            {
                WindUpSeconds = call.Has("windUpSeconds") ? call.GetNumber("windUpSeconds") : 0,
                RecoverySeconds = call.Has("recoverySeconds") ? call.GetNumber("recoverySeconds") : 0,
            }),
            waits: true);
        setup.Commands.AddEffectTime(
            "jump",
            static read => (read["seconds"] as float? ?? (float)Least) + (read.GetValueOrDefault("windUpSeconds") as float? ?? 0),
            static call => call.GetNumber("seconds") + (call.Has("windUpSeconds") ? call.GetNumber("windUpSeconds") : 0));
        setup.Commands.AddMovement("jump", "who", "to", MovementKind.InItsOwnTime);
        setup.Commands.Add(
            "animate",
            [who, CommandParameter.Text("clip"), CommandParameter.Formula("seconds", Least), CommandParameter.Number("times", least: 1).AsOptional(), CommandParameter.Flag("loops").AsOptional(), CommandParameter.Flag("keepsPose").AsOptional(), CommandParameter.Number("startAt", least: 0).AsOptional(), CommandParameter.Formula("speed", Least).AsOptional(), CommandParameter.InItsForm(Warp, TimeWarp.Form, TimeWarp.Read).AsOptional(), CommandParameter.Number("hitAt", least: 0).AsOptional(), CommandParameter.Formula("blendInSeconds", least: 0).AsOptional(), CommandParameter.Formula("blendOutSeconds", least: 0).AsOptional()],
            static (rule, call, giver) => giver.FollowRule(rule, new Attach(call["who"], new Animate(call.GetText("clip"), call.GetNumber("seconds"))
            {
                Times = call.Has("times") ? call.GetNumber("times") : null,
                Loops = call.Has("loops") && call.GetFlag("loops"),
                KeepsPose = call.Has("keepsPose") && call.GetFlag("keepsPose"),
                StartAt = call.Has("startAt") ? call.GetNumber("startAt") : 0,
                Speed = call.Has("speed") ? call.GetNumber("speed") : 1,
                TimeWarp = call.FindValue<TimeWarp>(Warp),
                BlendInSeconds = call.Has("blendInSeconds") ? call.GetNumber("blendInSeconds") : null,
                BlendOutSeconds = call.Has("blendOutSeconds") ? call.GetNumber("blendOutSeconds") : null,
            })),
            findFault: static read => read.GetValueOrDefault("clip") is "" ? "It has a 'clip'."
                : read.GetValueOrDefault("startAt") is float start && read.GetValueOrDefault("seconds") is float seconds && start >= seconds ? "'startAt' is within the 'seconds' of the clip."
                : read.GetValueOrDefault("hitAt") is float hit && !(hit >= (read.GetValueOrDefault("startAt") as float? ?? 0) && hit <= (read.GetValueOrDefault("seconds") as float? ?? hit)) ? "'hitAt' lies within the clip and not before 'startAt'."
                : read.GetValueOrDefault("hitAt") is float at && read.GetValueOrDefault(Warp) is TimeWarp warp && !(at >= warp.First && at <= warp.Last) ? "'timeWarp' does not come to 'hitAt'."
                : AnimateRule.FindFault(read.GetValueOrDefault(Warp) as TimeWarp, read.GetValueOrDefault("seconds") as float?, read.Keys.Any(static name => name is "startAt" or "speed" or "times" or "loops")) is { } fault ? fault
                : AnimateRule.FindFault(read.GetValueOrDefault("loops") is true, read.ContainsKey("times"), read.GetValueOrDefault("keepsPose") is true),
            onlyShows: true);
        setup.Commands.AddEffectTime(
            "animate",
            static read => read.GetValueOrDefault("hitAt") is not float hit ? null : read.GetValueOrDefault(Warp) is TimeWarp warp ? warp.FindTime(hit) : read.GetValueOrDefault("speed", 1f) is float speed ? (hit - (read.GetValueOrDefault("startAt") as float? ?? 0)) / speed : 0,
            static call => call.FindValue<TimeWarp>(Warp) is { } warp && call.Has("hitAt") ? warp.FindTime(call.GetNumber("hitAt")) : ((call.Has("hitAt") ? call.GetNumber("hitAt") : 0) - (call.Has("startAt") ? call.GetNumber("startAt") : 0)) / (call.Has("speed") ? call.GetNumber("speed") : 1));
        PushCommands.Add(setup, pushKinds ?? []);
        setup.Commands.Add("remove", [CommandParameter.Leaving("who")], static call => new Attach(call["who"], new Remove()), waits: false);
        setup.Commands.Add(
            "face", [who, at], static call => new Attach(call["who"], new TurnTo(MakeFace(call, "at"))), waits: true);
        setup.Commands.Add("put", [CommandParameter.Actors("who"), at], static call =>
        {
            IReadOnlyList<EntityId> who = call.GetAll("who");
            (NavigationPlace Place, float? Facing) there = call.TryGetPoint("at", out Vector3 point) ? (EntityMaker.PlaceAt(call.World, point), null) : EntityMaker.PlaceAt(call.World, call["at"]);
            NavigationPlace[] places = PlacesTogether.Arrange(call.World, who, there.Place, there.Facing ?? call.World.GetFacing(who[0]));
            return new PutBodies([.. who.Select((one, index) => new BodyPlacement(one, places[index], there.Facing ?? call.World.GetFacing(one)))]) { Within = PutWithin };
        });
        setup.Commands.AddMovement("put", "who", "at", MovementKind.AtOnce);
    }

    internal static NavigationPlace FindPlace(CommandCall call, string name) =>
        call.TryGetPoint(name, out Vector3 point) ? EntityMaker.PlaceAt(call.World, point) : EntityMaker.PlaceAt(call.World, call[name]).Place;

    private static Walk MakeWalk(CommandCall call, ActorOrders orders)
    {
        (WorldView world, EntityId who) = (call.World, call["who"]);
        float speed = call.Has("speed") ? call.GetNumber("speed") : orders.GetSpeed?.Invoke(world, who) ?? UnknownSpeed;
        long? arrivesAt = call.Has("seconds") ? world.Tick + Math.Max(1, (long)MathF.Round(call.GetNumber("seconds") * world.TicksPerSecond)) : null;
        Face? faces = call.Has("faces") ? MakeFace(call, "faces") : null;
        if (call.TryGetPoint("to", out Vector3 point))
        {
            return new Walk(EntityMaker.PlaceAt(world, point), speed) { ArrivesAt = arrivesAt, Faces = faces };
        }
        EntityId to = call["to"];
        return new Walk(EntityMaker.PlaceAt(world, to).Place, speed, PlacesTogether.GetRange(world, who, to)) { ArrivesAt = arrivesAt, Faces = faces };
    }

    private static Face MakeFace(CommandCall call, string name) =>
        call.TryGetPoint(name, out Vector3 point) ? new Face(place: EntityMaker.PlaceAt(call.World, point))
            : call.World.TryGetBody(call[name], out _) ? new Face(call[name])
            : new Face(place: EntityMaker.PlaceAt(call.World, call[name]).Place);
}
