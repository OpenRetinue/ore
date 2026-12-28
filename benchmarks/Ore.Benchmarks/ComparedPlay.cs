// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using Ore.Benchmarks.Scenes;
using Ore.Simulation;
using Ore.Simulation.State;

namespace Ore.Benchmarks;

/// <summary>A play of a scene for <see cref="CompareTable"/>, which finds this type by its name in each of the builds. Only types of .NET pass between builds, so keep the signature of <see cref="Open"/>.</summary>
internal static class ComparedPlay
{
    /// <returns>What plays a step, what gives the scene its orders between two steps, what writes the state of the world at the end, and what frees it. The first throws when a rule failed.</returns>
    [SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The caller frees it with the last delegate.")]
    public static (Action Step, Action Replenish, Func<byte[]> Write, Action Free) Open(string name, int people, int seed)
    {
        SceneKind kind = SceneList.All.FirstOrDefault(kind => kind.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
            ?? throw new ArgumentException($"There is no scene '{name}', but {string.Join(", ", SceneList.All.Select(static kind => kind.Name))}.", nameof(name));
        IScene scene = kind.Create(people, seed);
        World world = scene.World;
        return (Step, scene.Replenish, () => Write(world), scene.Dispose);

        void Step()
        {
            world.Step();
            if (world.Errors.Count > 0)
            {
                throw new InvalidOperationException($"{world.Errors[0].Name} failed in step {world.Tick} of {kind.Name}.", world.Errors[0].Exception);
            }
        }
    }

    private static byte[] Write(World world)
    {
        world.StepPaused();
        StateSnapshot snapshot = world.CreateSnapshot();
        world.CopyTo(snapshot);
        using MemoryStream json = new();
        using (Utf8JsonWriter writer = new(json))
        {
            snapshot.Write(writer);
        }
        return json.ToArray();
    }
}
