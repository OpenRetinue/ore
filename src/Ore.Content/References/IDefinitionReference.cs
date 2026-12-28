// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Content.References;

/// <summary>A reference, whatever kind of definition it points to.</summary>
internal interface IDefinitionReference
{
    DefinitionId Id { get; }

    /// <summary>The type of the definitions it points to.</summary>
    Type Kind { get; }

    /// <exception cref="InvalidOperationException">There is none.</exception>
    IDefinition Definition { get; }

    void Resolve(IDefinition definition);

    /// <summary>Gives it the definition and the id of that, for a reference that was written under a former id.</summary>
    void Rename(IDefinition definition);

    /// <summary>What is wrong with the definition that it points to, for what the reference is used for, or null. It is asked once it is resolved.</summary>
    bool HasCheck { get; }

    string? FindFault();
}
