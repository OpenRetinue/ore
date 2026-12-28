// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Reflection;
using System.Text.Json.Serialization;
using Ore.Content;
using Ore.Simulation.State;

namespace Ore.Simulation.Tests.State;

[TestClass]
public sealed class ConverterTests
{
    // The code for JSON is generated in the game's own assembly, which cannot use an internal converter. The tests here can,
    // so nothing else would show it.
    [TestMethod]
    public void GameCanUseEveryConverterOfAPublicType()
    {
        Type[] types = [.. typeof(WeakId).Assembly.GetExportedTypes(), .. typeof(DefinitionId).Assembly.GetExportedTypes()];
        Type[] converters = [.. types.Concat(types.SelectMany(type => type.GetMembers()))
            .Select(member => member.GetCustomAttribute<JsonConverterAttribute>()?.ConverterType).OfType<Type>()];

        Assert.Contains(typeof(WeakIdJsonConverter), converters);
        Assert.IsEmpty(converters.Where(converter => !converter.IsVisible));
    }
}
