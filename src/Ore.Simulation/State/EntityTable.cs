// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.State;

/// <summary>The entities that exist, and the counter that keeps an identifier from being issued twice.</summary>
internal sealed class EntityTable
{
    // The lowest is taken first, so that a loaded table issues what the saved one would have.
    private readonly SlotBits _freeSlots = new();
    private readonly SlotBits _heldSlots = new();
    private bool _holdsSlots;

    // The serial of the entity in each slot, or 0 when the slot is free.
    private readonly PagedArray<uint> _serials = new();
    private int _slotCount;

    public EntityTable()
    {
    }

    /// <summary>Restores a saved table.</summary>
    /// <exception cref="InvalidDataException">The identifiers contradict each other or the counter.</exception>
    public EntityTable(uint lastSerial, IReadOnlyCollection<EntityId> entities)
    {
        LastSerial = lastSerial;
        foreach (EntityId entity in entities)
        {
            Restore(entity);
        }
        for (int slot = 0; slot < _slotCount; slot++)
        {
            if (_serials.Get(slot) == 0)
            {
                _freeSlots.Add(slot);
            }
        }
    }

    public int Count { get; private set; }

    /// <summary>The serial issued last. It belongs in a save, since the entity that had it may be gone.</summary>
    public uint LastSerial { get; private set; }

    public bool Contains(EntityId entity) =>
        entity.Serial != 0 && _serials.Get(entity.Slot) == entity.Serial;

    public EntityId Add()
    {
        if (LastSerial == uint.MaxValue)
        {
            throw new InvalidOperationException("The simulation has issued every identifier there is.");
        }
        if (!_freeSlots.TryTakeLowest(out int slot))
        {
            slot = _slotCount++;
        }
        EntityId entity = new(slot, ++LastSerial);
        _serials.At(slot) = entity.Serial;
        Count++;
        return entity;
    }

    public void CopyTo(List<EntityId> entities)
    {
        for (int slot = 0; slot < _slotCount; slot++)
        {
            uint serial = _serials.Get(slot);
            if (serial != 0)
            {
                entities.Add(new EntityId(slot, serial));
            }
        }
    }

    public bool Remove(EntityId entity)
    {
        if (!Contains(entity))
        {
            return false;
        }
        _serials.At(entity.Slot) = 0;
        (_holdsSlots ? _heldSlots : _freeSlots).Add(entity.Slot);
        Count--;
        return true;
    }

    /// <summary>Keeps the slots of what is removed from now on from being issued again until <see cref="ReleaseSlots"/>.</summary>
    public void HoldSlots() => _holdsSlots = true;

    public void ReleaseSlots()
    {
        _holdsSlots = false;
        while (_heldSlots.TryTakeLowest(out int slot))
        {
            _freeSlots.Add(slot);
        }
    }

    private void Restore(EntityId entity)
    {
        // A new slot is used only when all others are taken, so a slot is always below the serial. This also keeps a
        // damaged save from asking for billions of slots.
        if (entity.Serial > LastSerial || (uint)entity.Slot >= entity.Serial)
        {
            throw new InvalidDataException($"The identifier {entity} was never issued.");
        }
        ref uint serial = ref _serials.At(entity.Slot);
        if (serial != 0)
        {
            throw new InvalidDataException($"The identifier {entity} has the slot of another entity.");
        }
        serial = entity.Serial;
        _slotCount = Math.Max(_slotCount, entity.Slot + 1);
        Count++;
    }
}
