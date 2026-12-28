// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Triggers;

namespace Ore.Simulation.Tests.Triggers;

[TestClass]
public sealed class TriggerStateTests
{
    private const int Inside = 0;
    private const int Lever = 1;

    private TriggerState _state;

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void FiresOnceAllIsMetInAnyOrderAndUsesUpNothingBefore(bool leverFirst)
    {
        TriggerSettings settings = new() { Conditions = 2 };
        Assert.IsFalse(Look(settings));
        _state = leverFirst ? _state.WithHappened(Lever) : _state.WithHolding(Inside, true);
        Assert.IsFalse(Look(settings));
        Assert.IsFalse(Look(settings));
        _state = leverFirst ? _state.WithHolding(Inside, true) : _state.WithHappened(Lever);
        Assert.IsTrue(Look(settings));

        Assert.IsFalse(Look(settings));
        _state = _state.WithHappened(Lever);
        Assert.IsTrue(Look(settings), "pulled again while somebody is still inside");
    }

    [TestMethod]
    public void WhatHoldsOnHasToStopBeforeItFiresAgain()
    {
        TriggerSettings settings = new() { Conditions = 1, MostTimes = 2 };
        for (int time = 0; time < 2; time++)
        {
            _state = _state.WithHolding(Inside, true);
            Assert.IsTrue(Look(settings));
            _state = _state.WithHolding(Inside, true).WithHolding(Lever, false);
            Assert.IsFalse(Look(settings));
            _state = _state.WithHolding(Inside, false);
            Assert.IsFalse(Look(settings));
        }
        _state = _state.WithHolding(Inside, true);
        Assert.IsFalse(Look(settings), "it has fired as often as it may");
        Assert.AreEqual(2, _state.TimesFired);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AfterARestItFiresAgainForWhoeverIsStillThereOnlyIfItRepeats(bool repeats)
    {
        TriggerSettings settings = new() { Conditions = 1, HasCooldown = true, RepeatsWhileHolding = repeats };
        _state = _state.WithHolding(Inside, true);
        Assert.IsTrue(Look(settings));
        Assert.IsFalse(Look(settings));
        _state = _state.AfterCooldown();
        Assert.AreEqual(repeats, Look(settings));

        _state = _state.WithHolding(Inside, false).WithHolding(Inside, true);
        Assert.AreEqual(!repeats, Look(settings), "whoever comes during a cooldown waits for its end");
        _state = _state.AfterCooldown();
        Assert.AreEqual(repeats, Look(settings));
    }

    [TestMethod]
    public void WhatHappensWhileItIsOffOrInItsCooldownIsForgotten()
    {
        TriggerSettings settings = new() { Conditions = 2, HasCooldown = true };
        _state = _state.WithHolding(Inside, true).WithHappened(Lever).WithOff(true);
        Assert.IsFalse(Look(settings));
        _state = _state.WithHappened(Lever).WithOff(false);
        Assert.IsFalse(Look(settings));
        _state = _state.WithHappened(Lever);
        Assert.IsTrue(Look(settings));

        _state = _state.WithHappened(Lever).AfterCooldown();
        Assert.IsFalse(Look(settings));
    }

    [TestMethod]
    public void UsesUpToThirtyTwoConditions()
    {
        TriggerSettings settings = new() { Conditions = TriggerSettings.MostConditions };
        for (int condition = 0; condition < TriggerSettings.MostConditions; condition++)
        {
            Assert.IsFalse(Look(settings));
            _state = _state.WithHappened(condition);
        }
        Assert.IsTrue(Look(settings));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _state.WithHappened(TriggerSettings.MostConditions));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new TriggerSettings { Conditions = 0 });
    }

    private bool Look(TriggerSettings settings) => _state.TryFire(settings, out _state);
}
