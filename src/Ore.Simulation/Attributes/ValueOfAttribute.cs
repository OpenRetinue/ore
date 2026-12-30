// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Attributes;

/// <summary>Answers a question with an attribute, for <see cref="GameAttributes.AsValue"/>.</summary>
internal sealed class ValueOfAttribute<TQuestion>(
    GameAttributes attributes, DefinitionId attribute, Func<TQuestion, EntityId> who, Func<TQuestion, double, double>? workOut)
    : Value<TQuestion>
    where TQuestion : struct
{
    private readonly GameAttributes _attributes = attributes;
    private readonly DefinitionId _attribute = attribute;
    private readonly Func<TQuestion, EntityId> _who = who;
    private readonly Func<TQuestion, double, double>? _workOut = workOut;

    // Whoever takes part beside the one asked about is not followed, and the function of a game may read anything. Whose attribute it is can change, such as from a mount to its rider.
    internal override bool IsSteadyFor(EntityId who, in TQuestion question) =>
        _workOut is null && !typeof(TQuestion).IsAssignableTo(typeof(INamesParticipants)) && _who(question) == who;

    protected internal override void Describe(in TQuestion question, QuestionScope scope)
    {
        if (question is INamesParticipants all)
        {
            all.Describe(scope);
        }
        else
        {
            scope.AddTarget(_who(question));
        }
    }

    protected internal override double GetBase(in TQuestion question, WorldView world)
    {
        double value = _attributes.Get(world, _who(question), _attributes[_attribute]);
        return _workOut is null ? value : _workOut(question, value);
    }
}
