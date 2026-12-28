// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Godot;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Ore.Godot.Tests;

[TestClass]
public sealed class ResourceHoldingTests
{
    private static readonly string Folder = TestHost.Folder + "resources/";

    [GodotTestMethod]
    public void AResourceIsLoadedOnceAndHeldUntilItsHolderIsFreed()
    {
        string path = Folder + "held.tres";
        DirAccess.MakeDirRecursiveAbsolute(Folder);
        using (Gradient saved = new())
        {
            ResourceSaver.Save(saved, path);
        }
        ResourcePreloader holder = new();

        Gradient? held = holder.Hold<Gradient>(path);

        Assert.IsNotNull(held);
        Assert.AreSame(held, holder.Hold<Gradient>(path));
        Assert.IsNull(holder.Hold<Texture2D>(path));
        Assert.IsNull(holder.Hold<Gradient>(Folder + "missing.tres"));
        held.Dispose();
        Assert.IsTrue(ResourceLoader.HasCached(path));
        holder.Free();
        Assert.IsFalse(ResourceLoader.HasCached(path));
    }
}
