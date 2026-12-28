// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Content.Reading;

/// <summary>On a record with a <see cref="ShortFormAttribute"/> that content writes many times: equal ones are read as one object.</summary>
[AttributeUsage(AttributeTargets.Class)]
internal sealed class SharedWhenEqualAttribute : Attribute;
