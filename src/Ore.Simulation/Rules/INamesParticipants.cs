// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


namespace Ore.Simulation.Rules;

/// <summary>A question that names whoever takes part in it, such as who strikes and with what, so that a value made of something else, such as of an
/// attribute, asks the rules of all of them.</summary>
public interface INamesParticipants
{
    /// <summary>Names whoever takes part in the question.</summary>
    void Describe(QuestionScope scope);
}
