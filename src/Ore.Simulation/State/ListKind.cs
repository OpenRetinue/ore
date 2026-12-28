// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;
using Ore.Simulation.Facts;

namespace Ore.Simulation.State;

/// <summary>A kind of state with any number of entries for each entity, in an order that is kept.</summary>
public sealed class ListKind<T> : StateKind
    where T : struct
{
    internal ListKind(string name, int version, int index, ValueForm<T> form)
        : base(name, version, index) => Form = form;

    internal ValueForm<T> Form { get; }

    /// <summary>What the entries of a record come back as, or null if they come back as they are.</summary>
    internal Func<IReadOnlyList<T>, IReadOnlyList<T>>? ComesBackAs { get; init; }

    /// <summary>An entry without what a load resets of it, or null if there is nothing.</summary>
    internal Func<T, FactResets, T>? EntryWithoutResets { get; init; }

    internal override bool HasResets => EntryWithoutResets is not null;

    internal override JsonElement WithoutResets(JsonElement saved, int version, FactResets resets) =>
        WriteLater([.. ((Values)Read(saved, version)).Are.Select(entry => EntryWithoutResets!(entry, resets))])();

    internal ItemMemory<T>? Memory { get; init; }

    internal override bool IsMemory => Memory is not null;

    internal override bool EndsWith(WorldView world, EntityId holder) => Memory?.EndsWith(world, holder) ?? EndsWithHolder;

    internal override bool IsWrittenBy(WorldView world, EntityId asker) => Memory?.IsWrittenBy(world, asker) == true;

    internal override void Join(EntityStore store, EntityId pile, EntityId other)
    {
        List<T> joined = [];
        Memory!.Join(ValuesOf(store, pile), other == default ? [] : ValuesOf(store, other), joined);
        store.ReplaceAll(pile, this, [.. joined]);
    }

    internal override IStateStore CreateStore() => new ListStore<T>(this);

    internal override Func<JsonElement>? Take(EntityStore store, EntityId entity)
    {
        List<T> values = ValuesOf(store, entity);
        return values.Count == 0 ? null : WriteLater(values);
    }

    private List<T> ValuesOf(EntityStore store, EntityId entity)
    {
        List<T> values = [];
        foreach (ListEntry<T> entry in store.Entries(entity, this))
        {
            values.Add(entry.Value);
        }
        return values;
    }

    /// <summary>Writes a list, which nothing changes until then, once it is asked to.</summary>
    internal Func<JsonElement> WriteLater(IReadOnlyList<T> values) => () => JsonSerializer.SerializeToElement(values.Select(value => Form.Write(value)));

    internal override bool IsAsNew(WorldView world, EntityStore store, EntityId entity, StateValue? asNew)
    {
        T[] first = asNew is Values made ? made.Are : [];
        int count = 0;
        foreach (ListEntry<T> entry in store.Entries(entity, this))
        {
            if (count == first.Length || !EqualityComparer<T>.Default.Equals(entry.Value, first[count]))
            {
                return false;
            }
            count++;
        }
        return count == first.Length;
    }

    private protected override StateValue ReadValue(JsonElement saved)
    {
        T[] entries = [.. saved.EnumerateArray().Select(entry => Form.Read(entry))];
        return new Values(this, ComesBackAs is null ? entries : [.. ComesBackAs(entries)]);
    }

    internal sealed class Values(ListKind<T> kind, T[] values) : StateValue
    {
        public override StateKind Kind => kind;

        public T[] Are => values;

        internal override void GiveTo(EntityStore store, EntityId entity) => store.ReplaceAll(entity, kind, values);
    }
}
