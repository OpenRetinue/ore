// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Facts;
using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <content>Keeps the facts of the world and of actors, and changes amounts.</content>
internal sealed partial class RuleRunner
{
    // What the call that is being made asked to set. Without a fact, it may be any of them.
    private readonly List<(EntityId Of, FactDefinition? Fact)> _askedFacts = [];

    private static readonly ListMatch<FactEntry, string> IsOf = static (in FactEntry entry, in string name) => entry.Name == name;

    public Request<FactSet> AskToSetFact(in SetFact request, EntityId asker)
    {
        EntityId holder = HolderOf(request.Fact, request.Of);
        if (asker != default)
        {
            _askedFacts.Add((holder, request.Fact));
        }
        return AskFor(_schema.SetFact, request with { Of = holder }, asker);
    }

    public double GetArriving(in ChangeAmount request) => _schema.ChangeAmount.Ask(View, request);

    public Request<double> AskToChangeAmount(in ChangeAmount request, EntityId asker)
    {
        ArgumentNullException.ThrowIfNull(request.Amount);
        if (!double.IsFinite(request.By))
        {
            throw new ArgumentException($"'{request.Amount}' cannot be changed by {request.By}.", nameof(request));
        }
        return AskFor(_schema.ChangeAmount, request, asker);
    }

    /// <exception cref="InvalidOperationException">The call that is being made has asked to set it.</exception>
    public void ThrowIfAskedToSet(FactDefinition fact, EntityId of)
    {
        foreach ((EntityId askedOf, FactDefinition? asked) in _askedFacts)
        {
            if (!ReadsWhatStillIs && askedOf == of && (asked is null || ReferenceEquals(asked, fact)))
            {
                throw new QuestionException(
                    $"The rule has asked to set '{fact.Id}' of {of}, which lands after this call. Read it before, or use Then.");
            }
        }
    }

    /// <summary>Whom to ask for a fact: the world for one of the world.</summary>
    /// <exception cref="ArgumentException">The fact is not declared, or one of an actor is asked of nobody or the world, or the reverse.
    /// </exception>
    public EntityId HolderOf(FactDefinition fact, EntityId of)
    {
        ArgumentNullException.ThrowIfNull(fact);
        if (!ReferenceEquals(_schema.FactNames?.FactOf(fact.Id.Value), fact))
        {
            throw new ArgumentException(
                $"The fact '{fact.Id}' is not one of those given to {nameof(RuleSchemaBuilder)}.{nameof(RuleSchemaBuilder.AddFacts)}.", nameof(fact));
        }
        bool isOfWorld = fact.Of == FactOwner.World;
        return isOfWorld == (of == default || of == _world) ? isOfWorld ? _world : of
            : throw new ArgumentException($"'{fact.Id}' is a fact of {(isOfWorld ? "the world" : "an actor")}, and not of {of}.", nameof(of));
    }

    private NewFactsValue StateOf(IReadOnlyList<NewFact> facts)
    {
        foreach (NewFact fact in facts)
        {
            if (!ReferenceEquals(_schema.FactNames?.FactOf(fact.Fact.Id.Value), fact.Fact) || fact.Fact.Of != FactOwner.Actor || !fact.Fact.Fits(fact.Value))
            {
                throw new ArgumentException($"Nobody can begin with {fact.Value} for '{fact.Fact.Id}'.", nameof(facts));
            }
        }
        return new NewFactsValue(_schema.Facts, [.. facts]);
    }

    public float GetFact(FactDefinition fact, EntityId of)
    {
        Kept.NoteFactRead(fact, of);
        return Store.TryFind(of, _schema.Facts, fact.Id.Value, IsOf, out FactEntry entry) && entry.TryGetValue(fact, out float value) ? value : fact.DefaultValue;
    }

    public void SetFact(in FactSet set)
    {
        string name = set.Fact.Id.Value;
        if (set.After == set.Fact.DefaultValue)
        {
            Store.RemoveFirst(set.Of, _schema.Facts, name, IsOf);
            return;
        }
        FactEntry entry = FactEntry.Of(set.Fact, set.After);
        if (!Store.ReplaceFirst(set.Of, _schema.Facts, name, IsOf, entry))
        {
            Store.Add(set.Of, _schema.Facts, entry);
        }
    }
}
