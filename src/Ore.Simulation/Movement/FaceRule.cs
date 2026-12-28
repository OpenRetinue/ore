// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Rules;

namespace Ore.Simulation.Movement;

/// <summary>Holds what a body is to face. The engine turns it, after all have moved.</summary>
internal sealed class FaceRule : Rule<Face, FaceState>
{
    public const string Name = "ore:face";

    protected internal override Lifetime? GetLifetime(Face parameters) => Lifetime.UntilDown;

    protected internal override bool SleepsWhileHeld(Face parameters) => true;

    protected internal override StackId? GetStack(Face parameters) => new(Name);

    protected internal override double? GetStrength(Face parameters) => parameters.Priority;

    protected internal override StackAnswer Meet(PresentRule present, in ArrivingRule<Face> arriving) =>
        present.Parameters is Face other && other.Priority == arriving.Parameters.Priority
            ? StackAnswer.Replace
            : StackAnswer.KeepBoth;
}
