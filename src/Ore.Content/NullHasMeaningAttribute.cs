// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


namespace Ore.Content;

/// <summary>Says that null is a value of this member, such as silence for a sound. In a definition that inherits, null then replaces what the parent
/// has, where it would else take it away.</summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class NullHasMeaningAttribute : Attribute;
