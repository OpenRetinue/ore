// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

#nullable enable

using System.Globalization;
using System.IO;
using System.Threading;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Ore.Godot.Tests;

[TestClass]
public sealed class PreviewArgumentsTests
{
    [GodotTestMethod]
    [DataRow("--play road --look a.png --from 1 --to 2.5 --every 0.5", "1 1.5 2 2.5")]
    [DataRow("--play road --look a.png --seconds 4,1,2.25", "1 2.25 4")]
    [DataRow("--speed 2 --play road --look a.png --from 3 --to 5", "3 4 5")]
    public void ALookShowsTheSecondsThatAreAskedFor(string line, string seconds)
    {
        Assert.IsTrue(PreviewArguments.TryRead(line.Split(' '), moviePath: "", out PreviewArguments? read, out string? fault), fault);
        Assert.AreEqual((PreviewMode.Look, seconds), (read.Mode, string.Join(' ', read.FindSeconds().Select(static one => one.ToString(CultureInfo.InvariantCulture)))));
    }

    [GodotTestMethod]
    [DataRow("--play road --origin 10,-0.5,5,3.14", "10 -0.5 5 3.14", null)]
    [DataRow("--play road --origin altar", null, "altar")]
    public void ASceneIsPlayedAtAPointOrAThing(string line, string? point, string? thing)
    {
        Assert.IsTrue(PreviewArguments.TryRead(line.Split(' '), moviePath: "", out PreviewArguments? read, out string? fault), fault);
        Assert.AreEqual((point, thing), (read.Origin is { } at ? string.Create(CultureInfo.InvariantCulture, $"{at.At.X} {at.At.Y} {at.At.Z} {at.Facing}") : null, read.OriginOf?.Value));
    }

    [GodotTestMethod]
    [DataRow("--play", "", "--play needs a value")]
    [DataRow("--play road --from x", "", "--from is a number from 0 on, and not 'x'")]
    [DataRow("--play road --from 3 --to 2", "", "--to is later than --from")]
    [DataRow("--play road --look a.png --seconds 1,,2", "", "--seconds has '', which is no second from 0 on")]
    [DataRow("--play road --look a.png --seconds 1 --to 2", "", "--seconds goes without --from, --to and --every")]
    [DataRow("--play road --every 2", "", "--seconds, --every and --columns go with --look")]
    [DataRow("--play road --origin 1,2", "", "--origin is x,y,z,facing or the name of a thing, and not '1,2'")]
    [DataRow("--play road --look a.png", "film.avi", "--look and --write-movie do not go together")]
    [DataRow("--play road --look a.png --idle-timeout 60", "", "--idle-timeout goes without --look, --list and --write-movie")]
    [DataRow("--play road --orders --list a.jsonl", "", "--orders goes without --look, --list and --write-movie")]
    public void AWrongArgumentIsNamed(string line, string moviePath, string expected)
    {
        Assert.IsFalse(PreviewArguments.TryRead(line.Split(' '), moviePath, out _, out string? fault));
        Assert.AreEqual(expected, fault);
    }

    [GodotTestMethod]
    [DataRow("play 3 5.5", "Preview 3 5.5  ")]
    [DataRow("play", "Stand 0   ")]
    [DataRow("picture 4.3 /tmp/an arm.png", "Picture 4.3   /tmp/an arm.png")]
    [DataRow("sheet 3 5.5 0.1 look.png", "Look 3 5.5 0.1 look.png")]
    [DataRow("play 5 3", "TO is later than FROM")]
    [DataRow("play 1 2 3", "the order is 'play [FROM [TO]]', with seconds from 0 on")]
    [DataRow("picture x a.png", "the order is 'picture SECOND FILE', with seconds from 0 on")]
    [DataRow("sheet 3 5 0.1 a.jpg", "'a.jpg' is no .png file")]
    [DataRow("pictur 3 a.png", "there is no order 'pictur', only play, picture, sheet and quit")]
    public void AnOrderSaysWhatToDoOrWhatIsWrong(string line, string expected)
    {
        Assert.IsTrue(PreviewArguments.TryRead(["--play", "road", "--orders"], moviePath: "", out PreviewArguments? all, out _));
        string said = PreviewOrder.TryRead(line, all, out PreviewOrder? order, out string? fault) && order.Job is { } job
            ? string.Create(CultureInfo.InvariantCulture, $"{job.Mode} {job.From} {job.To} {(job.Mode == PreviewMode.Look ? job.Every : null)} {job.LookPath}")
            : fault!;
        Assert.AreEqual(expected, said);
    }

    [GodotTestMethod]
    public void AChangeInAFurtherFolderIsNoticed()
    {
        string folder = Directory.CreateTempSubdirectory("ore-preview-").FullName;
        try
        {
            using ContentWatcher watcher = ContentWatcher.TryMake([folder, folder + "-that-is-missing"])!;
            Assert.IsFalse(watcher.TakeChange());
            File.WriteAllText(Path.Combine(folder, "road.json"), "[]");

            Assert.IsTrue(watcher.HasChanged(), "An order may come before the watcher tells.");
            Assert.IsTrue(SpinWait.SpinUntil(watcher.TakeChange, 5000));

            File.WriteAllText(Path.Combine(folder, "road.json"), "[1]");
            watcher.Remember();
            Assert.IsFalse(SpinWait.SpinUntil(watcher.TakeChange, 1000), "What was loaded already is no change.");

            string shader = Path.Combine(folder, "fire.gdshader");
            string include = Path.Combine(folder, "noise.gdshaderinc");
            File.WriteAllText(shader, "shader_type spatial;");
            File.WriteAllText(include, "");
            Assert.IsFalse(watcher.HasChanged(), "A new load would show the old one.");
            watcher.CountsCached = true;
            Assert.IsTrue(watcher.HasChanged());
            watcher.Remember();
            watcher.AcceptContent();
            Assert.AreSequenceEqual([shader, include], watcher.FindChanges().Added, "A new load has not taken it.");
            watcher.Accept();
            Assert.IsTrue(watcher.FindChanges().IsEmpty);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
