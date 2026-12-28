// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Content;
using Ore.Simulation.State;

namespace Ore.Presentation.Cues;

/// <summary>Something that happened, with all that is needed to show it after its owner is gone.</summary>
/// <param name="Name">The kind of moment, such as <c>harmed</c>.</param>
/// <param name="Who">Whom it happened to.</param>
/// <param name="Place">Where it happened, if that is known.</param>
/// <param name="Of">What it happened with, or the default.</param>
/// <param name="By">What did it, or the default.</param>
/// <param name="Against">What the target is, or the default.</param>
public readonly record struct CueMoment(string Name, EntityId Who, Vector3? Place = null, DefinitionId Of = default, DefinitionId By = default, DefinitionId Against = default);

/// <summary>What was chosen for a moment. A channel that is null is not named by any cue that fits, and one that <see cref="CueChannel.IsSilence"/>
/// is silent.</summary>
public readonly record struct CueChoice(CueChannel? Clip, CueChannel? Sound, CueChannel? Effect);

/// <summary>Tells which marks or families an id has, so that a cue for a mark fits what has it.</summary>
public interface ICueKinds
{
    /// <summary>Adds to <paramref name="chain"/> first the id itself and then its marks or families, the closest first.</summary>
    void AddChain(DefinitionId id, List<DefinitionId> chain);
}

/// <summary>Kinds that have no marks.</summary>
public sealed class NoMarks : ICueKinds
{
    /// <summary>The one instance, since it has no state.</summary>
    public static NoMarks Instance { get; } = new();

    /// <inheritdoc />
    public void AddChain(DefinitionId id, List<DefinitionId> chain) => chain.Add(id);
}
