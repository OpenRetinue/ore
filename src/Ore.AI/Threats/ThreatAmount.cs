// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.AI.Threats;

/// <summary>What the name <c>amount</c> gives while a formula about a threat is read.</summary>
internal sealed class ThreatAmount
{
    public const string Name = "amount";

    // Of nobody. It keeps the name out of formulas that are not about a threat.
    public const string Role = "threat";

    // A formula is read at once and asks for no other threat, so one is enough.
    [ThreadStatic]
    private static ThreatAmount? _lent;

    public double Value { get; private set; }

    public static ThreatAmount Of(double value)
    {
        ThreatAmount lent = _lent ??= new ThreatAmount();
        lent.Value = value;
        return lent;
    }
}
