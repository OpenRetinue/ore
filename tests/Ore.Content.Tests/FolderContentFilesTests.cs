// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Content.Tests;

[TestClass]
public sealed class FolderContentFilesTests
{
    private readonly DirectoryInfo _parent = Directory.CreateTempSubdirectory("ore-content-tests-");

    [TestCleanup]
    public void Delete() => _parent.Delete(recursive: true);

    [TestMethod]
    public void FilesAreListedAlikeOnEachSystem()
    {
        FolderContentFiles files = new(Path.Combine(_parent.FullName, "content"));
        Write("content/talks/smith.yarn");
        Write("content/talks/Zoe.yarn");
        Write("content/talks/inn/host.yarn");
        Write("content/quests/cave.json");
        File.SetAttributes(Write("content/talks/._smith.yarn"), FileAttributes.Hidden);

        Assert.AreSequenceEqual(["talks/Zoe.yarn", "talks/inn/host.yarn", "talks/smith.yarn"], files.List("talks"));
        Assert.AreEqual("content/talks/inn/host.yarn", files.ReadText("talks/inn/host.yarn"));
        Assert.IsEmpty(files.List("nothing"));
    }

    [TestMethod]
    public void NothingIsReadOutsideTheFolder()
    {
        FolderContentFiles files = new(Path.Combine(_parent.FullName, "content"));
        Write("content/people.json");
        string outside = Write("content-of-another/people.json");

        Assert.IsTrue(files.Exists("quests/../people.json"));
        Assert.IsEmpty(files.List("../content-of-another"));
        foreach (string path in (string[])["../content-of-another/people.json", outside])
        {
            Assert.IsFalse(files.Exists(path));
            Assert.Throws<IOException>(() => files.ReadText(path));
        }
    }

    [TestMethod]
    public void AFileThatIsNotUtf8IsRefused()
    {
        FolderContentFiles files = new(_parent.FullName);
        File.WriteAllBytes(Path.Combine(_parent.FullName, "people.json"), [0x22, 0xE9, 0x22]);

        Assert.Throws<IOException>(() => files.ReadText("people.json"));
    }

    // Each file has its own path as its text.
    private string Write(string path)
    {
        string full = Path.Combine(_parent.FullName, path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, path);
        return full;
    }
}
