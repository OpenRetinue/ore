// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Regions;
using Ore.Simulation.State;

namespace Ore.Simulation.Tests.Regions;

[TestClass]
public sealed class DeparturesTests
{
    private static readonly EntityId Wolf = new(1, 1);
    private static readonly EntityId Bear = new(2, 2);
    private static readonly DepartureDelay Asleep = new(60, Spread: 20);
    private static readonly DepartureDelay Body = new(10);

    private readonly Departures _departures = new();

    [TestMethod]
    [DataRow(0.0, 50.0)]
    [DataRow(0.5, 60.0)]
    [DataRow(1.0, 70.0)]
    public void WhatSleepsGoesAfterTheDelayOfItsKind(double roll, double after)
    {
        _departures.Left(Wolf, Asleep, now: 0, roll);

        Assert.IsFalse(_departures.TryTakeDue(after - 0.01, out _));
        Assert.IsTrue(_departures.TryTakeDue(after, out Departure due));
        Assert.AreEqual(new Departure(Wolf, after, DepartureReason.Away), due);
        Assert.IsFalse(_departures.TryTakeDue(1000, out _));
    }

    [TestMethod]
    public void WhoeverComesBackInTimeFindsItAsItWas()
    {
        _departures.Left(Wolf, Asleep, now: 0, roll: 0.5);
        _departures.Returned(Wolf);
        _departures.Left(Wolf, Asleep, now: 30, roll: 0.5);

        Assert.IsFalse(_departures.TryTakeDue(89, out _));
        Assert.IsTrue(_departures.TryTakeDue(90, out _));
    }

    [TestMethod]
    public void ABodyGoesWhetherAnybodyIsNearOrNot()
    {
        _departures.Left(Wolf, Asleep, now: 0, roll: 0.5);
        _departures.Died(Wolf, Body, now: 5, roll: 0.5);
        _departures.Returned(Wolf);
        _departures.Left(Wolf, Asleep, now: 6, roll: 0.5);

        Assert.IsTrue(_departures.TryTakeDue(15, out Departure due));
        Assert.AreEqual(DepartureReason.Died, due.Reason);
        Assert.IsFalse(_departures.TryTakeDue(1000, out _));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void OfThoseWhoGoAtOnceTheFirstMadeGoesFirst(bool isBearFirst)
    {
        foreach (EntityId who in (EntityId[])(isBearFirst ? [Bear, Wolf] : [Wolf, Bear]))
        {
            _departures.Left(who, Body, now: 0, roll: 0.5);
        }

        Assert.IsTrue(_departures.TryTakeDue(10, out Departure due));
        Assert.AreEqual(Wolf, due.Who);
    }

    [TestMethod]
    public void WhoeverIsBroughtBackStays()
    {
        _departures.Died(Wolf, Body, now: 0, roll: 0.5);
        _departures.Revived(Wolf);

        Assert.IsFalse(_departures.TryTakeDue(1000, out _));
    }

    [TestMethod]
    public void AKindThatNeverGoesIsNotScheduled()
    {
        _departures.Left(Wolf, Asleep, now: 0, roll: 0.5);
        _departures.Died(Wolf, DepartureDelay.Never, now: 1, roll: 0.5);

        Assert.IsEmpty(_departures.Scheduled);
    }

    [TestMethod]
    public void TheyGoInTheOrderOfTheirTimes()
    {
        _departures.Left(Wolf, Asleep, now: 0, roll: 0.5);
        _departures.Died(Bear, Body, now: 0, roll: 0.5);

        Assert.IsTrue(_departures.TryTakeDue(100, out Departure first));
        Assert.IsTrue(_departures.TryTakeDue(100, out Departure second));
        Assert.AreEqual((Bear, Wolf), (first.Who, second.Who));
    }

    [TestMethod]
    public void ASaveGivesBackWhatWaits()
    {
        _departures.Left(Wolf, Asleep, now: 0, roll: 0.5);
        Departures loaded = new();
        foreach (Departure departure in _departures.Scheduled)
        {
            loaded.Restore(departure);
        }

        Assert.IsTrue(loaded.TryTakeDue(60, out Departure due));
        Assert.AreEqual(Wolf, due.Who);
    }
}
