// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Content.Tests;

[TestClass]
public sealed class ContentErrorCodeTests
{
    [TestMethod]
    [DataRow("lower")]
    [DataRow("WITH SPACE")]
    [DataRow("")]
    public void CodeIsCapitalsDigitsAndHyphens(string text) =>
        Assert.Throws<ArgumentException>(() => new ContentErrorCode(text));
}
