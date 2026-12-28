// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Navigation;
using Ore.Simulation.Commands;
using Ore.Simulation.Definitions;
using Ore.Simulation.Movement;
using Ore.Simulation.Ragdolls;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;

namespace Ore.Simulation.Orders;

/// <summary>The commands <c>push</c> and <c>pull</c>, which throw somebody, and <c>lift</c> and <c>drop</c>, which hold somebody in the air and let them fall, and
/// <c>carry</c>, which moves them there.</summary>
internal static class PushCommands
{
    private const float DefaultSeconds = 0.4f;

    // The least that a formula for seconds counts as, since they cannot be 0.
    private const double LeastSeconds = 0.01;

    // The same for a height.
    private const double LeastHeight = 0.01;

    public static void Add(GameSetup setup, IReadOnlyCollection<string> kinds)
    {
        CheckKinds<Push>(setup, kinds, static push => push.Kind);
        CheckKinds<Lift>(setup, kinds, static lift => lift.Kind);
        CheckKinds<Ragdoll>(setup, kinds, static ragdoll => ragdoll.Kind);
        ConditionsByName conditions = setup.Rules.Conditions;
        CommandParameter[] common =
        [
            CommandParameter.Formula("metres", least: 0).AsOptional(),
            CommandParameter.Formula("least", least: 0).AsOptional(),
            CommandParameter.Formula("most", least: 0).AsOptional(),
            CommandParameter.Formula("seconds", LeastSeconds).AsOptional(),
            CommandParameter.Formula("secondsPerMetre", LeastSeconds).AsOptional(),
            CommandParameter.Flag("isEven").AsOptional(),
            CommandParameter.Place("faces").AsOptional(),
            CommandParameter.Flag("fallsOverEdges").AsOptional(),
            CommandParameter.Known("stoppedBy", "a condition of the game", conditions.Knows).AsOptional(),
            CommandParameter.Known("kind", "a kind of push", kinds.Contains).AsOptional(),
        ];
        setup.Commands.Add(
            "push",
            [CommandParameter.Somebody("who"), CommandParameter.Place("from"), .. common, CommandParameter.Formula("nearerThan", least: 0).AsOptional(), CommandParameter.Somebody("along").AsOptional()],
            static call => Make(call, "from", isPull: false),
            waits: false,
            findFault: static given => !given.ContainsKey("metres") && !given.ContainsKey("least") ? "it needs 'metres', or 'least' and 'most'"
                : given.ContainsKey("nearerThan") && !given.ContainsKey("along") ? "'nearerThan' needs 'along'"
                : FindFault(given));
        setup.Commands.Add(
            "pull",
            [CommandParameter.Somebody("who"), CommandParameter.Place("towards"), .. common, CommandParameter.Formula("nearEnough", least: 0).AsOptional()],
            static call => Make(call, "towards", isPull: true),
            waits: false,
            findFault: FindFault);
        setup.Commands.Add(
            "lift",
            [
                CommandParameter.Somebody("who"),
                CommandParameter.Formula("height", LeastHeight),
                CommandParameter.Formula("seconds", LeastSeconds),
                CommandParameter.Formula("riseSeconds", LeastSeconds).AsOptional(),
                CommandParameter.Known("kind", "a kind of push", kinds.Contains).AsOptional(),
            ],
            static call =>
            {
                Lift lift = new() { Height = call.GetNumber("height"), Seconds = call.GetNumber("seconds"), Kind = call.Has("kind") ? call.GetText("kind") : "" };
                return MakeAttach(call, call.Has("riseSeconds") ? lift with { RiseSeconds = call.GetNumber("riseSeconds") } : lift);
            },
            waits: false);
        setup.Commands.Add(
            "drop",
            [CommandParameter.Somebody("who"), CommandParameter.Formula("speed", least: 0).AsOptional()],
            static call => MakeAttach(call, new LetFall { Speed = call.Has("speed") ? call.GetNumber("speed") : 0 }),
            waits: false);
        setup.Commands.Add(
            "carry",
            [CommandParameter.Somebody("who"), CommandParameter.Place("to")],
            (setup.Rules.Movement ?? throw new InvalidOperationException("Movement is not declared yet.")).MoveLifted,
            static call => new MoveLifted(call["who"], OrderCommands.FindPlace(call, "to")));
    }

    private static void CheckKinds<T>(GameSetup setup, IReadOnlyCollection<string> kinds, Func<T, string> getKind)
        where T : RuleParameters =>
        setup.AddLastStep(() => setup.Content.FindAll<T>(nested: true).Where(one => getKind(one.Value) is { Length: > 0 } kind && !kinds.Contains(kind))
            .Select(one => one.Problem($"The game has no kind of push '{getKind(one.Value)}'.", ".kind")));

    private static Attach MakeAttach(CommandCall call, RuleParameters rule) =>
        new(call["who"], rule) { Source = call.Source == default ? null : call.Source, Ability = call.Ability };

    private static string? FindFault(IReadOnlyDictionary<string, object> given) =>
        given.ContainsKey("least") != given.ContainsKey("most") ? "'least' and 'most' go together"
        : given.ContainsKey("metres") && given.ContainsKey("least") ? "it has either 'metres', or 'least' and 'most'"
        : given.ContainsKey("seconds") && given.ContainsKey("secondsPerMetre") ? "it has either 'seconds' or 'secondsPerMetre'"
        : given.GetValueOrDefault("least") is float least && given["most"] is float most && least > most ? "its 'least' is above its 'most'"
        : null;

    private static Attach Make(CommandCall call, string name, bool isPull)
    {
        EntityId who = call["who"];
        NavigationPlace place = OrderCommands.FindPlace(call, name);
        float least = call.Has("metres") ? call.GetNumber("metres") : call.Has("least") ? call.GetNumber("least") : MeasureWay(call.World, who, place.Position);
        float most = call.Has("most") ? MathF.Max(least, call.GetNumber("most")) : least;
        bool isPerMeter = call.Has("secondsPerMetre");
        return MakeAttach(call, new Push(
            place, least * call.Share, most * call.Share, isPerMeter ? call.GetNumber("secondsPerMetre") : call.Has("seconds") ? call.GetNumber("seconds") : DefaultSeconds)
        {
            IsSecondsPerMeter = isPerMeter,
            IsPull = isPull,
            NearEnough = isPull && call.Has("nearEnough") ? call.GetNumber("nearEnough") : 0,
            NearerThan = call.Has("nearerThan") ? call.GetNumber("nearerThan") : 0,
            Along = call.Has("along") ? EntityMaker.PlaceAt(call.World, call["along"]).Facing : null,
            IsEven = call.Has("isEven") && call.GetFlag("isEven"),
            Faces = call.Has("faces") ? OrderCommands.FindPlace(call, "faces") : null,
            FallsOverEdges = call.Has("fallsOverEdges") && call.GetFlag("fallsOverEdges"),
            StoppedBy = call.Has("stoppedBy") ? call.GetText("stoppedBy") : null,
            Kind = call.Has("kind") ? call.GetText("kind") : "",
        });
    }

    // The whole way of a pull that names no length.
    private static float MeasureWay(WorldView world, EntityId who, Vector3 place) =>
        world.TryGetPlace(who, out NavigationPlace stands) ? ((place - stands.Position) with { Y = 0 }).Length() : 0;
}
