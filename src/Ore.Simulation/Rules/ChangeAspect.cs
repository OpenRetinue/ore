// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


namespace Ore.Simulation.Rules;

/// <summary>
/// Something about an entity that a screen shows and redraws when it changes, such as its amounts or what it holds. Each has a
/// number per entity, which <see cref="WorldView.GetRevision(State.EntityId, ChangeAspect)"/> reads. Games and modules add their
/// own through <see cref="ChangeAspects.Add"/>.
/// </summary>
public sealed class ChangeAspect
{
    internal ChangeAspect(string name, int index)
    {
        Name = name;
        Index = index;
    }

    /// <summary>The name, such as <c>quests</c>.</summary>
    public string Name { get; }

    internal int Index { get; }

    /// <summary>The <see cref="Name"/>.</summary>
    public override string ToString() => Name;
}
