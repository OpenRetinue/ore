// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Triggers;

/// <summary>Says that something was set off, such as a lever that was pulled or a camera that has seen somebody. It changes nothing
/// itself. Triggers in content hear it by the name of the thing.</summary>
/// <param name="Thing">What was set off. It is told.</param>
/// <param name="By">Who did it, or the default for nobody.</param>
public readonly record struct Signal(EntityId Thing, EntityId By);

/// <summary>The setup call for signals.</summary>
public static class SignalRules
{
    /// <summary>Declares that things can give a <see cref="Signal"/>. There is one such declaration, and whatever has to ask for signals
    /// is given its result. A game with a <see cref="Setup.GameSetup"/> has it in <see cref="Setup.GameSetup.Signals"/>.</summary>
    /// <exception cref="ArgumentException">It is declared already.</exception>
    public static TellOperation<Signal> AddSignals(this RuleSchemaBuilder rules)
    {
        ArgumentNullException.ThrowIfNull(rules);
        TellOperation<Signal> signals = new(static signal => signal.Thing);
        rules.AddOperation("triggers:signal", signals);
        return signals;
    }
}
