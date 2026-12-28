// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Combat;
namespace Ore.Simulation.Actors;

/// <summary>What has changed the life of an actor, as <see cref="LifeChanged"/> tells it.</summary>
public enum LifeChangeReason
{
    /// <summary>A blow, or harm by a rule such as a poison.</summary>
    Harm,

    /// <summary>Healing through <see cref="Life.Heal"/>.</summary>
    Healing,

    /// <summary>A death without harm, through <see cref="Life.Kill"/>.</summary>
    Killing,

    /// <summary>The dead was brought back, through <see cref="Life.Revive"/>.</summary>
    Reviving,

    /// <summary>It was set, which is neither harm nor healing.</summary>
    Setting,

    /// <summary>The full life fell, and the life was cut to it.</summary>
    LowerMaximum,

    /// <summary>It came back by itself, see <see cref="Rules.RuleSchemaBuilder.AddRegaining(Rules.Amount, Rules.Value{Rules.Regain}, float, float)"/>. <see cref="Healed"/> is not told.</summary>
    Regaining,
}
