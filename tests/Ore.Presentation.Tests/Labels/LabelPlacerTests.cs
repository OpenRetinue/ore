// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


using System.Numerics;
using Ore.Content;
using Ore.Presentation.Labels;
using Ore.Simulation;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Presentation.Tests.Labels;

[TestClass]
[DoNotParallelize]
public sealed class LabelPlacerTests
{
    private static readonly Vector2 Screen = new(1280, 720);
    private static readonly Vector2 Size = new(90, 18);

    private static readonly World World = new(new RuleSchemaBuilder().Build(new ContentReader()), ticksPerSecond: 1, seed: 1);
    private static readonly EntityId[] Ids = [.. Enumerable.Range(0, 100).Select(static _ => World.Create(new NewEntity()))];

    // Without gliding, each box is where it comes to rest.
    private static readonly LabelPlacerSettings AtOnce = new() { GlideSeconds = 0 };

    [TestMethod]
    public void InAHeapNoneIsOverAnotherAndTheRestIsCounted()
    {
        Random random = new(4);
        LabelRequest[] heap = [.. Enumerable.Range(0, 100).Select(index => new LabelRequest(IdOf(index), new(500 + (random.NextSingle() * 200), 300 + (random.NextSingle() * 120)), Size))];
        (LabelPlacer placer, LabelPlacer other) = (new(AtOnce), new(AtOnce));
        for (int frame = 0; frame < 60; frame++)
        {
            LabelRequest[] seen = [.. heap.Select(one => one with { Anchor = one.Anchor + (new Vector2(one.Anchor.Y / 300, 1) * frame) })];
            PlacedLabel[] placed = [.. placer.Place(seen, Screen, 1 / 60f)];
            PlacedLabel[] shown = [.. placed.Where(static one => one.IsShown)];

            Assert.AreSequenceEqual(placed, other.Place(seen, Screen, 1 / 60f).ToArray());
            Assert.IsTrue(shown.Length is > 20 and <= 40, $"{shown.Length} are shown.");
            Assert.AreEqual(100, shown.Sum(static one => one.More + 1));
            Assert.IsFalse(shown.Any(one => shown.Any(another => another != one && AreOver(one, another))), $"Two are over each other in frame {frame}.");
            Assert.IsTrue(shown.All(static one => Vector2.Distance(one.Position + (one.Size / 2), one.Anchor) <= 6.01f * Size.Y));
        }
        Assert.AreEqual(0, Allocations.WhenWarm(() => placer.Place(heap, Screen, 1 / 60f)));
    }

    [TestMethod]
    public void ASmallMoveOfTheCameraMovesNoBoxFromItsThing()
    {
        LabelPlacer placer = new(AtOnce);
        LabelRequest[] things = [.. Enumerable.Range(0, 8).Select(static index => new LabelRequest(IdOf(index), new(600 + (index * 7), 360 + (index * 3)), Size))];
        Vector2[] before = Offsets(placer.Place(things, Screen, 1));
        for (int frame = 1; frame <= 60; frame++)
        {
            // It turns and comes nearer, by a tenth of a percent in each frame and back again.
            float scale = 1 + (0.001f * MathF.Sin(frame));
            LabelRequest[] seen = [.. things.Select(one => one with { Anchor = (one.Anchor * scale) + new Vector2(frame, -frame) })];
            Vector2[] now = Offsets(placer.Place(seen, Screen, 1 / 60f));
            Assert.IsTrue(before.Zip(now).All(static pair => Vector2.Distance(pair.First, pair.Second) < 0.01f), $"One moved in frame {frame}.");
        }
    }

    [TestMethod]
    public void ABoxGlidesBackOnceItsPlaceHasBeenFreeForAWhile()
    {
        LabelPlacer placer = new();
        LabelRequest first = new(IdOf(0), new(600, 300), Size), second = new(IdOf(1), new(600, 305), Size);
        float away = Offsets(placer.Place([first, second], Screen, 0.1f))[1].Y;
        Assert.AreEqual(15, away, 0.01f, "It is there at once in the first frame.");

        Assert.AreEqual(away, Offsets(placer.Place([second], Screen, 0.2f))[0].Y, 0.01f);
        Assert.IsTrue(Offsets(placer.Place([second], Screen, 0.11f))[0].Y is > 0.5f and < 14);
        Assert.AreEqual(0, Offsets(placer.Place([second], Screen, 1))[0].Y, 0.01f);
    }

    [TestMethod]
    public void AtTheLimitOneThatComesBeforeWaitsForItsPlaceAndThePinnedOneDoesNot()
    {
        LabelPlacer placer = new(AtOnce with { MostShown = 1 });
        LabelRequest near = new(IdOf(0), new(300, 300), Size), far = new(IdOf(1), new(900, 300), Size), outside = new(IdOf(2), new(-5, 300), Size);
        Assert.AreEqual((true, 1), Of(placer.Place([near, far, outside], Screen, 0.1f)[0]), "Who is not on the screen is not counted.");

        Assert.IsTrue(placer.Place([far, near], Screen, 0.2f)[1].IsShown);
        Assert.IsTrue(placer.Place([near, far], Screen, 0.2f)[0].IsShown);
        Assert.IsTrue(placer.Place([far, near], Screen, 0.2f)[1].IsShown, "The other was before it only for a moment.");
        placer.Place([far, near], Screen, 0.2f);
        Assert.IsTrue(placer.Place([far, near], Screen, 0.1f)[0].IsShown);

        Assert.IsTrue(placer.Place([far, near with { IsPinned = true }], Screen, 0.01f)[1].IsShown);

        static (bool IsShown, int More) Of(PlacedLabel label) => (label.IsShown, label.More);
    }

    [TestMethod]
    public void AtTheEdgeABoxIsMovedInside()
    {
        LabelPlacer placer = new();
        LabelRequest thing = new(IdOf(0), new(100, 300), Size);
        placer.Place([thing], Screen, 0.1f);
        Assert.AreEqual(new Vector2(0, 291), placer.Place([thing with { Anchor = new(10, 300) }], Screen, 0.01f)[0].Position);
    }

    private static EntityId IdOf(int index) => Ids[index];

    private static Vector2[] Offsets(ReadOnlySpan<PlacedLabel> placed)
    {
        Vector2[] offsets = new Vector2[placed.Length];
        for (int index = 0; index < placed.Length; index++)
        {
            Assert.IsTrue(placed[index].IsShown);
            offsets[index] = placed[index].Position + (placed[index].Size / 2) - placed[index].Anchor;
        }
        return offsets;
    }

    private static bool AreOver(PlacedLabel one, PlacedLabel another)
    {
        Vector2 between = Vector2.Abs(one.Position - another.Position) - one.Size;
        return between.X < -0.02f && between.Y < -0.02f;
    }
}
