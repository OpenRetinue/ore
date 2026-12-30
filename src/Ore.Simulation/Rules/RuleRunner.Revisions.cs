// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Runtime.InteropServices;
using Ore.Content;
using Ore.Simulation.Facts;
using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <content>Counts what may change the values of an entity.</content>
internal sealed partial class RuleRunner
{
    // By slot, with the serial of the entity that the numbers are of. The numbers rise over all entities, so that none comes
    // back. Whoever has none has not changed.
    private readonly PagedArray<Revisions> _revisions = new();
    private long _lastRevision;

    public long LastRevision => _lastRevision;

    private static long _generations;

    public long Generation { get; } = Interlocked.Increment(ref _generations);

    // By slot and aspect, for the entity whose serial is in the same slot of the revisions.
    private readonly PagedArray<uint> _aspectRevisions = new();

    /// <summary>The number of an aspect of an entity, or 0 if it has not changed.</summary>
    public uint RevisionOf(EntityId entity, ChangeAspect aspect) =>
        RevisionsOf(entity).Serial == 0 ? 0 : _aspectRevisions.Get((entity.Slot * _aspectCount) + aspect.Index);

    /// <summary>Raises the number of an aspect of an entity.</summary>
    public void Raise(EntityId entity, ChangeAspect aspect)
    {
        Own(entity);
        _aspectRevisions.At((entity.Slot * _aspectCount) + aspect.Index) = (uint)++_lastRevision;
    }

    public KeptValues Kept { get; }

    /// <summary>Whether a save is being taken up.</summary>
    public bool IsLoading { get; set; }

    private readonly SharedNames _sharedNames = new();
    private readonly List<DefinitionId> _namedAttributes = [];

    /// <summary>Whether nothing is under way that changes what contributes to values without raising a number: what is only taken as given, rules of
    /// somebody dead or away that answer for once, or a contributing rule that has asked to end or has used itself up. A call that has asked for a change must not read what
    /// changes, which would not show in a kept value. While a world is loaded not all that contributes is there yet.</summary>
    public bool HasSettledValues =>
        !IsLoading && !TakesAsGiven && (AskedChanges.Count == 0 || ReadsWhatStillIs)
            && CountedOwner == default && _hasItsTurn == default && _askedFacts.Count == 0 && !Questions.HasUsedUp && !IsContributorEnding();

    /// <summary>Whether a question is under way that takes something as given, so that its answer holds for nothing else.</summary>
    public bool TakesAsGiven => _asIf is not null || _given is not null || _givenRanks is not null || _givenPlaces is not null || _givenAmounts is not null || _givenMade is not null || _judged is not null;

    public long RevisionOf(EntityId entity) => RevisionsOf(entity).OfAll;

    /// <summary>Notes a change of what contributes to the values of an entity, or of what it holds and wears.</summary>
    public void NoteChange(EntityId entity) => NoteChange(entity, KeptValues.Anything);

    private void NoteChange(EntityId entity, ulong changed)
    {
        RaiseValues(entity, changed);
        if (HasParts)
        {
            _toJudge.Add(entity);
        }
    }

    private void RaiseValues(EntityId entity, ulong changed)
    {
        NoteOtherChange(entity);
        Raise(entity, _schema.ChangeAspects.Values);
        Kept.Forget(entity, changed);
    }

    /// <summary>Notes that a fact of an entity has changed.</summary>
    public void NoteChange(EntityId entity, FactDefinition fact) => NoteChangeOfRead(entity, Kept.BitOf(fact));

    /// <summary>Notes that only a part of a state of an entity has changed.</summary>
    public void NoteChange(EntityId entity, StateKind kind, DefinitionId part)
    {
        if (kind.Aspect is { } aspect)
        {
            Raise(entity, aspect);
        }
        NoteChangeOfRead(entity, Kept.BitOf(kind, part));
    }

    private void NoteChangeOfRead(EntityId entity, ulong changed)
    {
        RaiseValues(entity, changed);
        // What nobody tells of may have changed as well.
        JudgeWhoReadLater(entity, changed | KeptValues.Other);
    }

    /// <summary>Notes a change that no contribution and no fact depends on, such as of a claim.</summary>
    public void NoteOtherChange(EntityId entity) => Own(entity) = new(entity.Serial, ++_lastRevision);

    /// <summary>Notes that a state of an entity has changed. A place or a facing changes too often to count, and an amount counts only in its aspect.</summary>
    public void NoteChange(EntityId entity, StateKind kind)
    {
        if (kind.Aspect is { } aspect)
        {
            Raise(entity, aspect);
        }
        if (kind == _schema.Facts)
        {
            NoteChangeOfRead(entity, KeptValues.Anything);
        }
        else if (kind.ChangesValues)
        {
            NoteChange(entity);
        }
        else if (kind == OnGround.PlaceKind || kind == OnGround.FacingKind)
        {
            return;
        }
        else if (Array.IndexOf(_amountStates, kind) >= 0)
        {
            Raise(entity, _schema.ChangeAspects.Amounts);
        }
        else if (Kept.BitsOf(kind) is not 0 and ulong read)
        {
            // Only those who read a part are judged: whether anybody has done so before is not the same after a load.
            RaiseValues(entity, read);
            JudgeWhoReadLater(entity, read);
        }
        else
        {
            NoteOtherChange(entity);
        }
    }

    /// <summary>Notes that a rule was attached, ended, fell asleep, woke or changed its state, which counts if it contributes to
    /// values.</summary>
    public void NoteChangeOfRule(EntityId use)
    {
        AttachedRule attached = Store.Get(use, _schema.Rule);
        RuleDeclaration declaration = attached.Declaration;
        Raise(OwnerOf(use), _schema.ChangeAspects.Rules);
        if (declaration.Aspect is { } aspect)
        {
            Raise(OwnerOf(use), aspect);
        }
        if (declaration.Contributes)
        {
            EntityId owner = OwnerOf(use);
            ulong changed = FindContributed(attached);
            NoteChange(owner, changed);
            if (ActingFor.TryGetValue(owner, out EntityId wearer))
            {
                NoteChange(wearer, changed);
            }
            if (Volumes.TryGetInside(owner, out HashSet<EntityId>? inside))
            {
                foreach (EntityId who in inside)
                {
                    NoteChange(who, changed);
                }
            }
            if (_memberships.TryGetValue(owner, out List<EntityId>? members))
            {
                foreach (EntityId member in members)
                {
                    NoteChange(OwnerOf(member), changed);
                }
            }
        }
    }

    // What reads a value to which a rule contributes.
    private ulong FindContributed(in AttachedRule attached)
    {
        if (attached.Attributes is not { } attributes || !attached.Declaration.ContributesOnlyToAttributes)
        {
            return KeptValues.Anything;
        }
        ulong contributed = 0;
        foreach (DefinitionId attribute in attributes)
        {
            contributed |= Kept.BitOf(attribute);
        }
        return contributed;
    }

    /// <summary>Says which rule a use is of and with which parameters, and asks for the attributes that it names. One whose answer fails is asked about none.</summary>
    private void SetRule(EntityId use, RuleDeclaration declaration, RuleParameters parameters)
    {
        AttachedRule attached = new(declaration, parameters);
        Store.Set(use, _schema.Rule, attached);
        if (!declaration.NamesAttributes)
        {
            return;
        }
        _namedAttributes.Clear();
        try
        {
            declaration.NameAttributes(parameters, _namedAttributes);
        }
        catch (Exception error)
        {
            _namedAttributes.Clear();
            Report(declaration.Name, use, error);
        }
        Store.Set(use, _schema.Rule, attached with { Attributes = _sharedNames.Get(CollectionsMarshal.AsSpan(_namedAttributes)) });
    }

    private bool IsContributorEnding()
    {
        foreach (EntityId use in _ending)
        {
            if (Store.Get(use, _schema.Rule).Declaration.Contributes)
            {
                return true;
            }
        }
        return false;
    }

    private Revisions RevisionsOf(EntityId entity)
    {
        Revisions revisions = _revisions.Get(entity.Slot);
        return revisions.Serial == entity.Serial ? revisions : default;
    }

    // Gives the slot to the entity, with nothing counted if it had another before.
    private ref Revisions Own(EntityId entity)
    {
        ref Revisions revisions = ref _revisions.At(entity.Slot);
        if (revisions.Serial != entity.Serial)
        {
            revisions = new(entity.Serial, 0);
            ForgetAspects(entity.Slot);
        }
        return ref revisions;
    }

    private void ForgetRevisions(EntityId entity)
    {
        if (RevisionsOf(entity).Serial != 0)
        {
            _revisions.At(entity.Slot) = default;
            ForgetAspects(entity.Slot);
        }
    }

    private void ForgetAspects(int slot)
    {
        for (int index = slot * _aspectCount; index < (slot + 1) * _aspectCount; index++)
        {
            _aspectRevisions.At(index) = 0;
        }
    }

    private readonly record struct Revisions(uint Serial, long OfAll);
}
