// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Narrative.Triggers;

/// <summary>How many triggers of a world are looked at, which says what they cost.</summary>
/// <param name="Repeated">How many are looked at every 0.5 seconds now, since nothing tells of what they wait for.</param>
/// <param name="InLastStep">How many had a look in the last step, whether for one of these or since something happened to them.</param>
public readonly record struct TriggerLooks(int Repeated, int InLastStep);
