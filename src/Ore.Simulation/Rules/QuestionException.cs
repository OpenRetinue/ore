// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Rules;

/// <summary>A question that has no answer. It is a mistake of whoever asked first, so no rule that is asked on the way is
/// left out because of it.</summary>
internal sealed class QuestionException(string message) : InvalidOperationException(message);
