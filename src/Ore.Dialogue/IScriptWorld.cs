// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation;

namespace Ore.Dialogue;

/// <summary>What a talk reads and changes.</summary>
public interface IScriptWorld
{
    /// <summary>For whatever the text leaves to chance.</summary>
    RandomNumbers Random { get; }

    /// <summary>The value of a name as conditions know it, such as <c>met_smith</c> or <c>speaker.mood</c>.</summary>
    /// <exception cref="KeyNotFoundException">There is no such name.</exception>
    float Read(string name);

    /// <summary>What a function of the game says about the definition with an id, such as for <c>holds(rusty-key)</c>.</summary>
    /// <param name="name">The function, as conditions know it.</param>
    /// <param name="id">The id.</param>
    /// <param name="second">The second id, for a function of two, such as <c>distance(captain, gate)</c>.</param>
    /// <exception cref="KeyNotFoundException">There is no such function or definition.</exception>
    float Ask(string name, string id, string? second = null);

    /// <summary>Whether somebody in the talk has a role.</summary>
    bool IsHere(string role);

    /// <summary>Sets a fact. It is read with the new value from now on.</summary>
    /// <exception cref="KeyNotFoundException">There is no such fact.</exception>
    void SetFact(string name, float value);

    /// <summary>What the script counts for itself over all talks, such as how often somebody was at a node. It is 0 at first.</summary>
    float GetCount(string name);

    /// <inheritdoc cref="GetCount"/>
    void SetCount(string name, float count);
}
