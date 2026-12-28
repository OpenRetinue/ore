// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <summary>Whose rules are asked for a value. Those of the world always are.</summary>
public readonly ref struct QuestionScope
{
    private readonly Participants _participants;

    internal QuestionScope(Participants participants) => _participants = participants;

    /// <summary>The question is about this one.</summary>
    /// <exception cref="ArgumentException">It is the default identifier.</exception>
    public void AddTarget(EntityId entity) => _participants.AddTarget(entity);

    /// <summary>This one does what is asked about, or is the default for nobody.</summary>
    public void SetSource(EntityId entity) => _participants.Source = entity;

    /// <summary>It is done with this, or the default for nothing.</summary>
    public void SetMeans(EntityId entity) => _participants.Means = entity;
}
