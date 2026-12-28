// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Collections.Immutable;

namespace Ore.Characters.Equipment;

/// <summary>
/// The stance that what is held gives, which the body stands, moves and is animated in. The first rule that matches wins,
/// so a game lists its special cases first, such as a shield with anything, and ends with a rule for two empty hands.
/// </summary>
public sealed class StanceTable
{
    /// <param name="rules">The rules in the order they are tried.</param>
    /// <param name="fallback">The stance when no rule matches.</param>
    /// <exception cref="ArgumentException">A rule names a grip below <see cref="StanceRule.Any"/>.</exception>
    public StanceTable(ImmutableArray<StanceRule> rules, int fallback)
    {
        Rules = rules.IsDefault ? [] : rules;
        foreach (StanceRule rule in Rules)
        {
            if (rule.Main < StanceRule.Any || rule.Off < StanceRule.Any)
            {
                throw new ArgumentException($"The rule for stance {rule.Stance} names a grip below {StanceRule.Any}.", nameof(rules));
            }
        }
        Fallback = fallback;
    }

    /// <summary>The rules in the order they are tried.</summary>
    public ImmutableArray<StanceRule> Rules { get; }

    /// <summary>The stance when no rule matches.</summary>
    public int Fallback { get; }

    /// <summary>The stance for these grips.</summary>
    /// <param name="main">The grip in the main hand, or <see cref="StanceRule.Empty"/>.</param>
    /// <param name="others">The grip in each other hand, or <see cref="StanceRule.Empty"/>. A rule has to match all of them. Without another hand
    /// it is as if one were empty.</param>
    public int Find(int main, params ReadOnlySpan<int> others)
    {
        foreach (StanceRule rule in Rules)
        {
            if (Matches(rule.Main, main) && MatchesAll(rule.Off, others))
            {
                return rule.Stance;
            }
        }
        return Fallback;
    }

    /// <summary>
    /// The stance for what is worn. Only items in use count, so a set that is not chosen gives no stance. An item that takes several hands
    /// counts once: in the main hand, where it leaves the others empty, or in the first of the others.
    /// </summary>
    /// <param name="worn">What is worn now.</param>
    /// <param name="hands">The slots of the hands, the main hand first.</param>
    /// <param name="sets">The weapon sets, or null when there are none.</param>
    /// <param name="chosen">The index of the chosen set, ignored without sets.</param>
    /// <param name="grips">How each item is held.</param>
    public int Find<TGrips>(ReadOnlySpan<WornItem> worn, ReadOnlySpan<int> hands, WeaponSets? sets, int chosen, TGrips grips)
        where TGrips : IItemGrips
    {
        if (hands.IsEmpty)
        {
            return Fallback;
        }
        int inMain = Wielding.FindIn(worn, hands[0], sets, chosen);
        Span<int> others = stackalloc int[hands.Length - 1];
        int count = 0;
        for (int hand = 1; hand < hands.Length; hand++)
        {
            int held = Wielding.FindIn(worn, hands[hand], sets, chosen);
            if (held < 0 || held == inMain)
            {
                others[count++] = StanceRule.Empty;
            }
            else if (!Wielding.IsInAny(worn[held].Slots, hands[1..hand]))
            {
                others[count++] = grips.GetGrip(worn[held].Item);
            }
        }
        return Find(inMain < 0 ? StanceRule.Empty : grips.GetGrip(worn[inMain].Item), others[..count]);
    }

    private static bool MatchesAll(int rule, ReadOnlySpan<int> grips)
    {
        if (grips.IsEmpty)
        {
            return Matches(rule, StanceRule.Empty);
        }
        foreach (int grip in grips)
        {
            if (!Matches(rule, grip))
            {
                return false;
            }
        }
        return true;
    }

    private static bool Matches(int rule, int grip) => rule == StanceRule.Any || rule == grip;
}
