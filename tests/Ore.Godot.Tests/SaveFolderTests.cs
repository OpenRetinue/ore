// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Ore.Godot.Tests;

[TestClass]
public sealed class SaveFolderTests
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());

    [TestCleanup]
    public void Delete() => Directory.Delete(_path, recursive: true);

    [GodotTestMethod]
    public void AFileThatDidNotChangeStaysWithTheNextSave()
    {
        SaveFolder save = new(_path);
        save.Write(new Dictionary<string, byte[]> { ["party"] = [1], ["north"] = [2] });
        save.Write(new Dictionary<string, byte[]> { ["party"] = [3] });
        CollectionAssert.AreEqual(new byte[] { 3 }, save.Read("party"));
        CollectionAssert.AreEqual(new byte[] { 2 }, save.Read("north"));
        Assert.IsNull(save.Read("south"));
        Assert.HasCount(5, Directory.GetFiles(_path));
    }

    [GodotTestMethod]
    [DataRow("north.3", 2)]
    [DataRow("party.3", 2)]
    [DataRow("save.json.3", 2)]
    [DataRow("save.previous.json.3", 2)]
    [DataRow("save.previous.json", 3)]
    public void ASaveThatStopsHalfwayLeavesAWholeOneAndTheNextGoesOn(string stopsAt, int last)
    {
        SaveFolder save = new(_path);
        for (byte number = 1; number <= 2; number++)
        {
            save.Write(new Dictionary<string, byte[]> { ["north"] = [number], ["party"] = [number] });
        }
        // It cannot be written, since a folder has its name.
        string inTheWay = Path.Combine(_path, stopsAt);
        File.Delete(inTheWay);
        Directory.CreateDirectory(inTheWay);

        Assert.Throws<Exception>(() => save.Write(new Dictionary<string, byte[]> { ["north"] = [3], ["party"] = [3] }));

        Assert.AreEqual(last, save.Read("party")!.Single());
        Assert.AreEqual(last, save.Read("north")!.Single());
        Assert.AreEqual(last == 2 ? 1 : (int?)null, save.ReadPrevious("party")?.Single());
        Directory.Delete(inTheWay);
        save.Write(new Dictionary<string, byte[]> { ["party"] = [5] });
        Assert.AreEqual(5, save.Read("party")!.Single());
        Assert.AreEqual(last, save.ReadPrevious("party")!.Single());
    }

    [GodotTestMethod]
    [DataRow("party.2")]
    [DataRow("save.json")]
    public void TheSaveBeforeIsReadWhenTheLastIsDamaged(string damaged)
    {
        SaveFolder save = new(_path);
        save.Write(new Dictionary<string, byte[]> { ["party"] = [1] });
        Assert.IsNull(save.ReadPrevious("party"));
        save.Write(new Dictionary<string, byte[]> { ["party"] = [2] });

        File.WriteAllBytes(Path.Combine(_path, damaged), [9]);

        Assert.ThrowsExactly<InvalidDataException>(() => save.Read("party"));
        CollectionAssert.AreEqual(new byte[] { 1 }, save.ReadPrevious("party"));
    }

    [GodotTestMethod]
    public void ANewSaveAfterTheLastWasLostKeepsTheOneBefore()
    {
        SaveFolder save = new(_path);
        save.Write(new Dictionary<string, byte[]> { ["party"] = [1] });
        save.Write(new Dictionary<string, byte[]> { ["party"] = [2] });
        File.Delete(Path.Combine(_path, "save.json"));

        save.Write(new Dictionary<string, byte[]> { ["party"] = [3] });

        CollectionAssert.AreEqual(new byte[] { 3 }, save.Read("party"));
        CollectionAssert.AreEqual(new byte[] { 1 }, save.ReadPrevious("party"));
    }

    [GodotTestMethod]
    public void NothingIsWrittenThatALoadWouldRefuse()
    {
        SaveFolder save = new(_path);
        save.Write(new Dictionary<string, byte[]> { ["party"] = [1], ["north"] = [2] });
        Assert.ThrowsExactly<InvalidOperationException>(() => save.Write(
            new Dictionary<string, byte[]> { ["north"] = [3], ["party"] = [4] },
            static (name, _) => { if (name == "party") { throw new InvalidOperationException(); } }));
        CollectionAssert.AreEqual(new byte[] { 1 }, save.Read("party"));
        CollectionAssert.AreEqual(new byte[] { 2 }, save.Read("north"));
    }

    [GodotTestMethod]
    public void WhatElseLiesInTheFolderStays()
    {
        Directory.CreateDirectory(_path);
        string[] others = ["settings.json", "party.png", "north.old", "3.1"];
        foreach (string other in others)
        {
            File.WriteAllBytes(Path.Combine(_path, other), [9]);
        }
        SaveFolder save = new(_path);
        save.Write(new Dictionary<string, byte[]> { ["party"] = [1], ["north"] = [2] });
        save.Write(new Dictionary<string, byte[]> { ["party"] = [3], ["north"] = [4] });
        save.Write(new Dictionary<string, byte[]> { ["party"] = [5], ["north"] = [6] });
        CollectionAssert.AreEquivalent(
            (string[])[.. others, "save.json", "save.previous.json", "party.2", "north.2", "party.3", "north.3"],
            Array.ConvertAll(Directory.GetFiles(_path), Path.GetFileName));
    }

    [GodotTestMethod]
    public void AFileOfASaveThatBrokeOffIsDeletedByTheNext()
    {
        SaveFolder save = new(_path);
        save.Write(new Dictionary<string, byte[]> { ["party"] = [1], ["north"] = [2] });
        File.WriteAllBytes(Path.Combine(_path, "north.2"), [9]);
        File.WriteAllBytes(Path.Combine(_path, "save.json.2"), [9]);
        save.Write(new Dictionary<string, byte[]> { ["party"] = [3] });
        Assert.HasCount(5, Directory.GetFiles(_path));
    }

    [GodotTestMethod]
    [DataRow("save.json")]
    [DataRow("save.previous.json")]
    [DataRow("")]
    [DataRow("../party")]
    public void ANameThatIsNoneOrTakenIsRefused(string name)
    {
        SaveFolder save = new(_path);
        save.Write(new Dictionary<string, byte[]> { ["party"] = [1] });
        Assert.ThrowsExactly<ArgumentException>(() => save.Write(new Dictionary<string, byte[]> { [name] = [2] }));
        CollectionAssert.AreEqual(new byte[] { 1 }, save.Read("party"));
    }

    [GodotTestMethod]
    public void NothingIsReadBeforeTheFirstSave()
    {
        Directory.CreateDirectory(_path);
        SaveFolder save = new(_path);
        Assert.IsFalse(save.Exists);
        Assert.IsNull(save.Read("party"));
    }

    [GodotTestMethod]
    public void ADamagedFileIsRefused()
    {
        SaveFolder save = new(_path);
        save.Write(new Dictionary<string, byte[]> { ["party"] = [1, 2, 3] });
        File.WriteAllBytes(Directory.GetFiles(_path, "party.*").Single(), [1, 2]);
        Assert.ThrowsExactly<InvalidDataException>(() => save.Read("party"));
    }

    [GodotTestMethod]
    [DataRow("")]
    [DataRow("null")]
    [DataRow("""{"Number":1}""")]
    [DataRow("""{"Number":1,"Files":null}""")]
    [DataRow("""{"Number":1,"Files":{"party":null}}""")]
    [DataRow("""{"Number":1,"Files":{"party":{}}}""")]
    [DataRow("""{"Number":1,"Files":{"party":{"File":null,"Sha256":""}}}""")]
    public void ADamagedManifestIsRefused(string manifest)
    {
        Directory.CreateDirectory(_path);
        File.WriteAllText(Path.Combine(_path, "save.json"), manifest);
        Assert.ThrowsExactly<InvalidDataException>(() => new SaveFolder(_path).Read("party"));
    }
}
