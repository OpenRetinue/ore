// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


namespace Ore.Simulation.Attributes;

/// <summary>An attribute that the start of another one reads.</summary>
/// <param name="Attribute">The attribute.</param>
/// <param name="IsBase">Whether it reads the base value, and not the current one.</param>
public readonly record struct AttributeRead(AttributeDefinition Attribute, bool IsBase);
