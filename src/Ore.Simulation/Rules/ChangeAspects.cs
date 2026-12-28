// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


namespace Ore.Simulation.Rules;

/// <summary>The aspects whose changes are counted: those of the engine, and those added while the schema is built.</summary>
public sealed class ChangeAspects
{
    private readonly List<ChangeAspect> _all = [];
    private bool _isClosed;

    internal ChangeAspects()
    {
        Values = Add("ore:values");
        Amounts = Add("ore:amounts");
        Items = Add("ore:items");
        Wearing = Add("ore:wearing");
        Rules = Add("ore:rules");
        Abilities = Add("ore:abilities");
        Claims = Add("ore:claims");
    }

    /// <summary>What its values depend on: rules that contribute, its facts, and what it holds and wears.</summary>
    public ChangeAspect Values { get; }

    /// <summary>Any of its amounts, life among them. A maximum is a value.</summary>
    public ChangeAspect Amounts { get; }

    /// <summary>What it holds itself, not what is inside those.</summary>
    public ChangeAspect Items { get; }

    /// <summary>What it wears, in which slots, and whether that does nothing since a need fails.</summary>
    public ChangeAspect Wearing { get; }

    /// <summary>Any of its rules attached, ended, asleep, awake or changed in its state, such as for its effects.</summary>
    public ChangeAspect Rules { get; }

    /// <summary>The abilities it knows, and one that it begins or ends using.</summary>
    public ChangeAspect Abilities { get; }

    /// <summary>The claims on it.</summary>
    public ChangeAspect Claims { get; }

    /// <summary>All of them, in the order they were added.</summary>
    public IReadOnlyList<ChangeAspect> All => _all;

    /// <summary>Adds an aspect of a game or a module, to be raised through
    /// <see cref="RuleSchemaBuilder.CountChanges(State.StateKind, ChangeAspect)"/> or a rule.</summary>
    /// <param name="name">A name that no other aspect has, such as <c>example:quests</c>.</param>
    /// <exception cref="ArgumentException">The name is taken or empty.</exception>
    /// <exception cref="InvalidOperationException">The schema is already built.</exception>
    public ChangeAspect Add(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (_isClosed)
        {
            throw new InvalidOperationException("The schema is already built.");
        }
        if (_all.Exists(aspect => aspect.Name == name))
        {
            throw new ArgumentException($"'{name}' is already an aspect.", nameof(name));
        }
        ChangeAspect added = new(name, _all.Count);
        _all.Add(added);
        return added;
    }

    internal void Close() => _isClosed = true;
}
