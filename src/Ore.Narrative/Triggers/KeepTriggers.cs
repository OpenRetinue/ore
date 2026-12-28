// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Rules;

namespace Ore.Narrative.Triggers;

/// <summary>The one rule of the world that hears for all triggers.</summary>
internal sealed record KeepTriggers : RuleParameters;
