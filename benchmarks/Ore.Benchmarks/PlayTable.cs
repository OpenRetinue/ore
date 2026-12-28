// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Globalization;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Ore.Benchmarks.Scenes;
using Ore.Simulation;
using Ore.Simulation.Abilities;
using Ore.Simulation.Actors;
using Ore.Simulation.Movement;
using Ore.Simulation.State;

namespace Ore.Benchmarks;

/// <summary>Plays every scene and prints what came about, to see before and after a change whether it alters the play. A scene plays
/// the same as long as its hash of the play is the same. The hash of the state also changes when more or other state is saved. Both
/// are the same in each run on one machine, and may differ between machines, whose mathematical functions round differently.</summary>
internal static class PlayTable
{
    private const int Steps = 1000;

    public static void Print()
    {
        Console.WriteLine($"What came about in {Steps} steps of each scene");
        Console.WriteLine($"{"Scene",-10} {"People",6} {"Used",7} {"Refused",7} {"Attacks",7} {"Deaths",6} {"Moves",8} {"Errors",6}  {"Play",-12} {"State",-12}");
        RuleErrors failed = new();
        foreach (SceneKind kind in SceneList.All)
        {
            using IScene scene = kind.Create(kind.People, 1);
            Console.WriteLine(Play(kind, scene, failed));
        }
        failed.Print();
    }

    private static string Play(SceneKind kind, IScene scene, RuleErrors failed)
    {
        World world = scene.World;
        using IncrementalHash play = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        int used = 0, refused = 0, attacks = 0, deaths = 0, moves = 0, errors = 0;
        void Note<T>(T what)
            where T : notnull => play.AppendData(Encoding.UTF8.GetBytes(string.Create(CultureInfo.InvariantCulture, $"{what}\n")));
        world.Events.Listen<AbilityUsed>(told => { used++; Note(told.Event); });
        world.Events.Listen<AbilityRefused>(told => { refused++; Note((told.Event.User, told.Event.Ability, told.Event.Why.Kind)); });
        world.Events.Listen<Attacked>(told => { attacks++; Note(told.Event.Outcome.LifeLost); });
        world.Events.Listen<Died>(told => { deaths++; Note(told.Event); });
        for (int step = 0; step < Steps; step++)
        {
            world.Step();
            errors += world.Errors.Count;
            failed.Note(world, kind.Name, step + 1);
            foreach (BodyChange change in world.BodyChanges)
            {
                moves++;
                Note(change.Body);
                Vector4 now = new(change.Place.Position, change.Facing);
                play.AppendData(MemoryMarshal.AsBytes(new ReadOnlySpan<Vector4>(in now)));
            }
            scene.Replenish();
        }
        return string.Create(
            CultureInfo.InvariantCulture,
            $"{kind.Name,-10} {kind.People,6} {used,7} {refused,7} {attacks,7} {deaths,6} {moves,8} {errors,6}  {Short(play.GetHashAndReset()),-12} {Short(HashOfState(world)),-12}");
    }

    private static byte[] HashOfState(World world)
    {
        world.StepPaused();
        StateSnapshot snapshot = world.CreateSnapshot();
        world.CopyTo(snapshot);
        using MemoryStream json = new();
        using (Utf8JsonWriter writer = new(json))
        {
            snapshot.Write(writer);
        }
        return SHA256.HashData(json.ToArray());
    }

    private static string Short(byte[] hash) => Convert.ToHexString(hash)[..12];
}
