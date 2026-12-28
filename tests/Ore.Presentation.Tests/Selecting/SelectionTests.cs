// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Microsoft.VisualStudio.TestTools.UnitTesting;
using Ore.Content;
using Ore.Presentation.Selecting;
using Ore.Simulation;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Presentation.Tests.Selecting;

[TestClass]
public sealed class SelectionTests
{
    private static readonly World World = new(new RuleSchemaBuilder().Build(new ContentReader()), ticksPerSecond: 1, seed: 1);
    private static readonly EntityId A = World.Create(new NewEntity());
    private static readonly EntityId B = World.Create(new NewEntity());
    private static readonly EntityId C = World.Create(new NewEntity());

    private readonly Selection _selection = new();

    [TestMethod]
    public void BoxKeepsTheFocusIfItIsInTheBox()
    {
        _selection.Select(B);
        Assert.IsTrue(_selection.Select([A, B, A]));
        AssertIs(focus: B, A, B);

        Assert.IsTrue(_selection.Select([C, A]));
        AssertIs(focus: C, C, A);
        Assert.IsFalse(_selection.Select([C, A]));

        Assert.IsTrue(_selection.Select([]));
        AssertIs(focus: default);
    }

    [TestMethod]
    public void OneMoreGetsTheFocusAndABoxMoreDoesNot()
    {
        Assert.IsTrue(_selection.Add([A, B]));
        AssertIs(focus: A, A, B);
        Assert.IsTrue(_selection.Add(C));
        AssertIs(focus: C, A, B, C);

        Assert.IsFalse(_selection.Add([A, B]));
        Assert.IsTrue(_selection.Add(A));
        Assert.IsFalse(_selection.Add(A));
        AssertIs(focus: A, A, B, C);
    }

    [TestMethod]
    public void FocusGoesToTheNextWhenItsOwnerIsTakenOutOrGone()
    {
        _selection.Select([A, B, C]);
        _selection.SetFocus(B);

        Assert.IsTrue(_selection.Toggle(B));
        AssertIs(focus: C, A, C);
        Assert.IsTrue(_selection.RemoveWhere(entity => entity == C));
        AssertIs(focus: A, A);
        Assert.IsFalse(_selection.RemoveWhere(entity => entity == C));
        Assert.IsTrue(_selection.Toggle(B));
        AssertIs(focus: B, A, B);
        Assert.IsTrue(_selection.RemoveWhere(_ => true));
        AssertIs(focus: default);
    }

    [TestMethod]
    public void NextIsAmongTheSelectedIfThereAreSeveralAndElseInTheParty()
    {
        EntityId[] party = [A, B, C];
        _selection.Select([C, A]);
        Assert.IsTrue(_selection.SelectNext(party));
        AssertIs(focus: A, C, A);

        _selection.Select(A);
        Assert.IsTrue(_selection.SelectNext(party, maySelect: entity => entity != B));
        AssertIs(focus: C, C);
        Assert.IsTrue(_selection.SelectNext(party));
        AssertIs(focus: A, A);
        Assert.IsFalse(_selection.SelectNext(party, maySelect: _ => false));
        AssertIs(focus: A, A);

        _selection.Select([]);
        _selection.SelectNext(party, isForward: false);
        AssertIs(focus: C, C);
        _selection.Select([]);
        _selection.SelectNext(party);
        AssertIs(focus: A, A);
    }

    private void AssertIs(EntityId focus, params EntityId[] members)
    {
        CollectionAssert.AreEqual(members, _selection.Members.ToArray());
        Assert.AreEqual(focus, _selection.Focus);
    }
}
