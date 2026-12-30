// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Simulation.Commands;
using Ore.Simulation.Definitions;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;

namespace Ore.Simulation.Things;

/// <summary>The setup call for a camera that shakes.</summary>
public static class CameraShakeRules
{
    private const float Least = 0.01f;

    /// <summary>Adds the command <c>shake_camera {strength} {seconds} {at} {reach} {innerReach} {measuredFrom} {move} {axes} {swells}</c>, which tells
    /// <see cref="CameraShaken"/>. Without <c>at</c> it is felt everywhere.</summary>
    /// <returns>What a rule of the game requests to shake the camera itself.</returns>
    /// <exception cref="ArgumentException">It is added already.</exception>
    public static TellOperation<CameraShaken> AddCameraShakes(this GameSetup setup)
    {
        ArgumentNullException.ThrowIfNull(setup);
        TellOperation<CameraShaken> shaken = new(static shake => shake.At);
        setup.Rules.AddOperation("things:shake-camera", shaken);
        setup.Commands.Add(
            "shake_camera",
            [
                CommandParameter.Formula("strength", least: 0),
                CommandParameter.Formula("seconds", Least),
                CommandParameter.Place("at").AsOptional(),
                CommandParameter.Number("reach", Least).AsOptional(),
                CommandParameter.Number("innerReach", least: 0).AsOptional(),
                CommandParameter.OneOf<ShakeDistance>("measuredFrom").AsOptional(),
                CommandParameter.Lengths("move").AsOptional(),
                CommandParameter.OneOf<ShakeAxes>("axes").AsOptional(),
                CommandParameter.Number("swells", least: 1).AsOptional(),
            ],
            (rule, call, giver) => giver.Follow(rule.Request(shaken, Read(call))),
            findFault: FindFault,
            onlyShows: true);
        return shaken;
    }

    private static string? FindFault(IReadOnlyDictionary<string, object> read) =>
        read.ContainsKey("reach") && !read.ContainsKey("at") ? "'reach' goes with 'at'."
        : !read.ContainsKey("reach") && (read.ContainsKey("innerReach") || read.ContainsKey("measuredFrom")) ? "'innerReach' and 'measuredFrom' go with 'reach'."
        : read.GetValueOrDefault("innerReach") is float inner && read["reach"] is float reach && inner >= reach ? "'innerReach' is below 'reach'."
        : read.ContainsKey("axes") && !read.ContainsKey("move") ? "'axes' goes with 'move'."
        : read.GetValueOrDefault("swells") is float swells && !float.IsInteger(swells) ? "'swells' is a whole number."
        : read.GetValueOrDefault("strength") is 0f && read.GetValueOrDefault("move") is null or Vector3 { X: 0, Y: 0, Z: 0 } ? "It does nothing with a 'strength' of 0 and no 'move'."
        : null;

    private static CameraShaken Read(CommandCall call)
    {
        bool isPoint = call.TryGetPoint("at", out Vector3 point);
        EntityId at = isPoint || !call.Has("at") ? call.World.Entity : call["at"];
        Vector3? from = isPoint ? point : call.Has("at") ? EntityMaker.PlaceAt(call.World, at).Place.Position : null;
        return new(at, from, call.GetNumber("strength"), call.GetNumber("seconds"), call.Has("reach") ? call.GetNumber("reach") : null)
        {
            Move = call.TryGetPoint("move", out Vector3 move) ? move : default,
            Axes = call.Has("axes") ? call.GetOneOf<ShakeAxes>("axes") : default,
            Swells = call.Has("swells") ? (int)call.GetNumber("swells") : null,
            InnerReach = call.Has("innerReach") ? call.GetNumber("innerReach") : 0,
            MeasuredFrom = call.Has("measuredFrom") ? call.GetOneOf<ShakeDistance>("measuredFrom") : null,
        };
    }
}
