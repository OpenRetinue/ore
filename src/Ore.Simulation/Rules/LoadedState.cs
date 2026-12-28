// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <summary>The state of a world that is being loaded, for <see cref="RuleSchemaBuilder.AddLoadCheck"/>.</summary>
public sealed class LoadedState
{
    private const int MostMisfitsTold = 5;

    private readonly RuleSchema _schema;
    private readonly EntityStore _store;
    private readonly List<string> _misfits = [];
    private int _misfitCount;

    internal LoadedState(RuleSchema schema, EntityStore store, EntityId world) => (_schema, _store, World) = (schema, store, world);

    /// <summary>The entity that stands for the world.</summary>
    public EntityId World { get; }

    /// <summary>Finds who has a state.</summary>
    /// <param name="kind">The state.</param>
    /// <param name="found">Gets them in place of what it has.</param>
    public void FindWith(StateKind kind, List<EntityId> found)
    {
        ArgumentNullException.ThrowIfNull(found);
        found.Clear();
        foreach (EntityId entity in _store.With(kind))
        {
            found.Add(entity);
        }
    }

    /// <summary>Whether somebody has a state.</summary>
    public bool Has(EntityId entity, StateKind kind) => _store.Has(entity, kind);

    /// <summary>Refuses the save, since something in it does not fit the content. <see cref="World.Load"/> throws once all checks are done.</summary>
    /// <param name="misfit">Who and what does not fit, as a sentence. The error has the first few of all.</param>
    public void Refuse(string misfit)
    {
        if (_misfitCount++ < MostMisfitsTold)
        {
            _misfits.Add(misfit);
        }
    }

    internal void ThrowIfRefused()
    {
        if (_misfitCount > 0)
        {
            string more = _misfitCount > _misfits.Count ? $" There are {_misfitCount - _misfits.Count} more." : "";
            throw new InvalidDataException($"The save does not fit the content. {string.Join(' ', _misfits)}{more}");
        }
    }

    /// <summary>Reads a state of somebody who has it.</summary>
    public T Get<T>(EntityId entity, StateKind<T> kind)
        where T : struct => _store.Get(entity, kind);

    /// <summary>The rules that <see cref="Attach.GivenBy"/> names something for.</summary>
    internal List<(EntityId Use, EntityId Owner, DefinitionId Giver, string Rule)> FindGiven()
    {
        List<(EntityId Use, EntityId, DefinitionId, string)> found = [];
        foreach (EntityId use in _store.With(_schema.GivenBy))
        {
            if (_store.TryGetTarget(use, _schema.Owner, out EntityId owner) && _store.TryGet(use, _schema.Rule, out AttachedRule rule))
            {
                found.Add((use, owner, _store.Get(use, _schema.GivenBy), rule.Declaration.Name));
            }
        }
        found.Sort(static (left, right) => left.Use.Serial.CompareTo(right.Use.Serial));
        return found;
    }

    /// <inheritdoc cref="SavedState.Gone"/>
    internal IReadOnlyList<string> Gone => _store.Gone;

    /// <summary>Whether a rule has these parameters, as the save writes them.</summary>
    internal bool HasParameters(EntityId use, RuleParameters parameters)
    {
        AttachedRule attached = _store.Get(use, _schema.Rule);
        return attached.Declaration.AreAlike(attached.Parameters, parameters);
    }

    /// <summary>Every use of a rule, with its owner.</summary>
    internal List<(EntityId Owner, TParameters Parameters)> FindRules<TParameters>()
        where TParameters : RuleParameters
    {
        List<(EntityId, TParameters)> found = [];
        foreach (EntityId use in _store.With(_schema.Rule))
        {
            if (_store.Get(use, _schema.Rule).Parameters is TParameters parameters && _store.TryGetTarget(use, _schema.Owner, out EntityId owner))
            {
                found.Add((owner, parameters));
            }
        }
        return found;
    }

    /// <summary>The parameters of every use of a rule.</summary>
    public IReadOnlyList<TParameters> GetRules<TParameters>()
        where TParameters : RuleParameters => [.. FindRules<TParameters>().Select(static found => found.Parameters)];

    /// <summary>Reads a list.</summary>
    /// <param name="entity">Who has it.</param>
    /// <param name="kind">The list.</param>
    /// <param name="found">Gets the values in place of what it has.</param>
    public void GetList<T>(EntityId entity, ListKind<T> kind, List<T> found)
        where T : struct
    {
        ArgumentNullException.ThrowIfNull(found);
        found.Clear();
        foreach (ListEntry<T> entry in _store.Entries(entity, kind))
        {
            found.Add(entry.Value);
        }
    }

    /// <summary>Gives a list of an entity these values in place of those that it has.</summary>
    public void SetList<T>(EntityId entity, ListKind<T> kind, ReadOnlySpan<T> values)
        where T : struct => _store.ReplaceAll(entity, kind, values);
}
