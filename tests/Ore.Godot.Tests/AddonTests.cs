// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Godot;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Ore.Godot.Tests;

[TestClass]
public sealed class AddonTests
{
    [GodotTestMethod]
    public void AddonScriptLoadsFromTheLinkedFolder() =>
        Assert.IsNotNull(ResourceLoader.Load<CSharpScript>("res://addons/ore/TargetsImport.cs"));
}
