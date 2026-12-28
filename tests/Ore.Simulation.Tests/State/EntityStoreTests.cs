// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Globalization;
using System.Text.Json;
using Ore.Simulation.State;

namespace Ore.Simulation.Tests.State;

[TestClass]
public sealed class EntityStoreTests
{
    // Set this to check more runs than the few that every test run makes.
    private const string RunsVariable = "ORE_STATE_CHECK_RUNS";

    // A damaged chain of links can make a test endless. In milliseconds, and enough for many runs.
    private const int LongestTest = 300_000;

    [TestMethod]
    [TestCategory("Slow")]
    [Timeout(LongestTest)]
    public void RandomChangesMatchAPlainModel()
    {
        int runs = int.Parse(
            Environment.GetEnvironmentVariable(RunsVariable) ?? "5", NumberStyles.None, CultureInfo.InvariantCulture);
        for (int seed = 1; seed <= runs; seed++)
        {
            try
            {
                new StateModelCheck(seed).Run(rounds: 3000);
            }
            catch (Exception error)
            {
                throw new AssertFailedException($"The run with seed {seed} failed: {error}", error);
            }
        }
    }

    [TestMethod]
    public void KindOfAnotherSchemaIsRefused()
    {
        EntityStore store = new(OneKind(out _));
        OneKind(out StateKind<int> other);
        EntityId entity = store.Create();

        Assert.ThrowsExactly<ArgumentException>(() => store.Set(entity, other, 1));
        Assert.ThrowsExactly<ArgumentException>(() => store.Has(entity, other));
    }

    [TestMethod]
    public void KindWithoutDueTimesCannotBeAskedForThem()
    {
        EntityStore store = new(OneKind(out StateKind<int> kind));

        Assert.ThrowsExactly<ArgumentException>(() => store.TryTakeDue(kind, 1, out _));
    }

    [TestMethod]
    [DoNotParallelize]
    [Timeout(LongestTest)]
    public void SteadyStepAllocatesNothing()
    {
        StateSchemaBuilder schema = new();
        StateKind<int> number = schema.AddState("test:number", 1, NumberForms.Default.Int32, dueTick: value => value + 5);
        ListKind<int> list = schema.AddList("test:list", 1, NumberForms.Default.Int32, dueTick: value => value + 5);
        LinkKind link = schema.AddLink("test:link", TargetRemoval.ClearLink);
        StateSchema built = schema.Build();
        EntityStore store = new(built);
        StateSnapshot snapshot = new(built);
        using Utf8JsonWriter writer = new(Stream.Null);
        for (int i = 0; i < 1000; i++)
        {
            store.Set(store.Create(), number, i);
        }

        for (int step = 0; step < 30; step++)
        {
            Step(store, number, list, link);
            store.CopyTo(snapshot);
            snapshot.Write(writer);
            writer.Reset();
        }
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int step = 0; step < 30; step++)
        {
            Step(store, number, list, link);
            store.CopyTo(snapshot);
            snapshot.Write(writer);
            writer.Reset();
        }

        Assert.AreEqual(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.AreEqual(1000, store.Count);
    }

    [TestMethod]
    [DoNotParallelize]
    public void ManyMoreEntitiesNeverCopyMoreThanOneArrayInAStep()
    {
        StateSchemaBuilder schema = new();
        StateKind<int> number = schema.AddState("test:number", 1, NumberForms.Default.Int32);
        LinkKind link = schema.AddLink("test:link", TargetRemoval.ClearLink);
        EntityStore store = new(schema.Build());
        List<EntityId> entities = new(1500);
        long most = 0;
        while (entities.Count < 1500)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 8; i++)
            {
                EntityId entity = store.Create();
                store.Set(entity, number, entities.Count);
                store.Link(entity, link, entities.Count == 0 ? entity : entities[^1]);
                entities.Add(entity);
            }
            store.GrowAhead();
            most = Math.Max(most, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        // The largest are the links, 32 bytes for each of 2048. The rest is for pages.
        Assert.IsLessThanOrEqualTo((2048 * 32) + 10_000, most);
        Assert.AreSequenceEqual(Enumerable.Range(0, entities.Count), entities.Select(entity => store.Get(entity, number)));
        Assert.IsTrue(entities.Skip(1).Index().All(one => store.TryGetTarget(one.Item, link, out EntityId target) && target == entities[one.Index]));
    }

    [TestMethod]
    [DoNotParallelize]
    public void EmptyingMoreListsThanEverBeforeAllocatesNothing()
    {
        StateSchemaBuilder schema = new();
        ListKind<int> list = schema.AddList("test:list", 1, NumberForms.Default.Int32);
        EntityStore store = new(schema.Build());
        (EntityId Entity, ulong Key)[] entries = new (EntityId, ulong)[1000];
        for (int index = 0; index < entries.Length; index++)
        {
            EntityId entity = store.Create();
            entries[index] = (entity, store.Add(entity, list, index));
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        foreach ((EntityId entity, ulong key) in entries)
        {
            store.Remove(entity, list, key);
        }

        Assert.AreEqual(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    // Replaces one entity in ten while all of them are listed, and changes the lists and links of the others.
    private static void Step(EntityStore store, StateKind<int> number, ListKind<int> list, LinkKind link)
    {
        EntityId leader = store.Create();
        foreach (EntityId entity in store.With(number))
        {
            int value = store.Get(entity, number);
            if (value % 10 == 0)
            {
                store.Remove(entity);
                store.Set(store.Create(), number, value + 1);
            }
            else
            {
                store.Set(entity, number, value + 1);
                store.ReplaceAll(entity, list, [value, value, value]);
                store.Add(entity, list, value);
                store.Link(entity, link, leader);
                foreach (ListEntry<int> entry in store.Entries(entity, list))
                {
                    store.Remove(entity, list, entry.Key);
                    store.Add(entity, list, entry.Value);
                }
            }
        }
        foreach (EntityId entity in store.Sources(leader, link))
        {
            store.Clear(entity, link);
            store.Link(entity, link, leader);
        }
        store.Remove(leader);
        int tick = store.Count;
        while (store.TryTakeDue(number, tick, out _) || store.TryTakeDue(list, tick, out _, out _))
        {
        }
    }

    private static StateSchema OneKind(out StateKind<int> kind)
    {
        StateSchemaBuilder schema = new();
        kind = schema.AddState("test:number", 1, NumberForms.Default.Int32);
        return schema.Build();
    }
}
