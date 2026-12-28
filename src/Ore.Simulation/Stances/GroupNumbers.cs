// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content.Formulas;
using Ore.Simulation.Facts;

namespace Ore.Simulation.Stances;

/// <summary>What the names about a group give while a <see cref="StanceChoice.When"/> is read.</summary>
internal sealed class GroupNumbers
{
    // Of nobody, which keeps the names out of all other formulas.
    public const string Role = "group that chooses";

    // A condition is read at once and asks for no other group, so one is enough.
    [ThreadStatic]
    private static GroupNumbers? _lent;

    private double _membersUp, _fallenShare, _secondsSinceFall;

    public static GroupNumbers Of(int membersUp, double fallenShare, double secondsSinceFall)
    {
        GroupNumbers lent = _lent ??= new GroupNumbers();
        (lent._membersUp, lent._fallenShare, lent._secondsSinceFall) = (membersUp, fallenShare, secondsSinceFall);
        return lent;
    }

    public static void AddTo(FactNames names)
    {
        Add("members_up", static group => group._membersUp);
        Add("fallen_share", static group => group._fallenShare);
        Add("seconds_since_fall", static group => group._secondsSinceFall);

        void Add(string name, Func<GroupNumbers, double> read) =>
            names.AddName(new GameName(name, FormulaType.Number, scope => scope.About is GroupNumbers group ? (float)read(group) : 0) { Roles = [Role] });
    }
}
