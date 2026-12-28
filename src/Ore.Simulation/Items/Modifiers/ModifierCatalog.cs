// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Diagnostics.CodeAnalysis;
using Ore.Content;

namespace Ore.Simulation.Items.Modifiers;

/// <summary>Every modifier of the content.</summary>
public sealed class ModifierCatalog<TGift>
{
    private readonly Dictionary<DefinitionId, ItemModifier<TGift>> _byId = [];
    private readonly List<ItemModifier<TGift>> _all = [];

    /// <exception cref="ArgumentException">Two have one id, or one is not valid.</exception>
    public ModifierCatalog(IEnumerable<ItemModifier<TGift>> modifiers)
    {
        ArgumentNullException.ThrowIfNull(modifiers);
        foreach (ItemModifier<TGift> modifier in modifiers)
        {
            if (!double.IsFinite(modifier.Weight) || modifier.Weight < 0)
            {
                throw new ArgumentException($"The modifier '{modifier.Id}' weighs {modifier.Weight}.", nameof(modifiers));
            }
            foreach ((string name, ModifierRoll roll) in modifier.Rolls)
            {
                if (!roll.IsValid)
                {
                    throw new ArgumentException($"The roll '{name}' of the modifier '{modifier.Id}' is not a range.", nameof(modifiers));
                }
            }
            if (!_byId.TryAdd(modifier.Id, modifier))
            {
                throw new ArgumentException($"There are two modifiers '{modifier.Id}'.", nameof(modifiers));
            }
            _all.Add(modifier);
        }
    }

    /// <summary>The modifiers in the order they were given, the order that picks go through.</summary>
    public IReadOnlyList<ItemModifier<TGift>> All => _all;

    /// <summary>Finds a modifier by its id, and returns false if there is none.</summary>
    public bool TryGet(DefinitionId id, [MaybeNullWhen(false)] out ItemModifier<TGift> modifier) => _byId.TryGetValue(id, out modifier);
}
