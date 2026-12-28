// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Rules;

namespace Ore.Simulation.Tests.Rules;

[TestClass]
public sealed class RefusalTests
{
    [TestMethod]
    public void TheReasonFillsTheFieldsThatItsTemplateNamesAndKeepsOtherBraces()
    {
        Refusal refusal = new("it costs {Number:0.#} {Of}, not {Missing}") { Number = 2.04, Of = new("mana") };

        Assert.AreEqual("it costs 2 mana, not {Missing}", refusal.Reason);
    }
}
