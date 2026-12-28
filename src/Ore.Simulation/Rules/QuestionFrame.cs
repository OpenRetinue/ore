// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <summary>What one question needs while it is asked. One that is asked on the way has a frame of its own.</summary>
internal sealed class QuestionFrame(RuleRunner runner)
{
    public Participants Participants { get; } = new(runner);

    // Large enough from the start, since a deep question can meet its first crowd of rules long after the others have grown.
    public List<Answerer> Answerers { get; } = new(64);

    public List<Contribution> Contributions { get; } = new(64);
}

/// <summary>A use of a rule that is to be asked.</summary>
internal readonly record struct Answerer(EntityId Use, EntityId Owner, AttachedRule Attached, Role Role, ReplaceStage Stage);
