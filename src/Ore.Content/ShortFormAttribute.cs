// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


namespace Ore.Content;

/// <summary>Says that content may write the value of one member alone in place of the whole object, as in <c>5</c> for <c>{ "amount": 5 }</c>. In a definition
/// that inherits, a value alone changes this member and leaves the others. On a record it is all that is needed. On a converter that reads the short form
/// by itself it says how that one merges.</summary>
/// <param name="member">The name of the member in JSON. Its own value cannot be an object, which would be read as the long form.</param>
[AttributeUsage(AttributeTargets.Class)]
public sealed class ShortFormAttribute(string member) : Attribute
{
    /// <summary>The name of the member in JSON.</summary>
    public string Member { get; } = member;
}
