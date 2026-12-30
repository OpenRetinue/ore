// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Attributes;

/// <summary>Asks for the current value of an attribute. Rules contribute to it through <see cref="IContribute{TQuestion}"/>.</summary>
/// <param name="Who">Whose it is.</param>
/// <param name="Attribute">Which one.</param>
public readonly record struct AttributeValue(EntityId Who, AttributeDefinition Attribute) : IAttributeQuestion;

internal sealed class CurrentAttribute(GameAttributes attributes) : Value<AttributeValue>
{
    private readonly GameAttributes _attributes = attributes;

    internal override DefinitionId? GetAttribute(in AttributeValue question) => question.Attribute.Id;

    protected internal override void Describe(in AttributeValue question, QuestionScope scope) => scope.AddTarget(question.Who);

    protected internal override double GetBase(in AttributeValue question, WorldView world) =>
        _attributes.Evaluate(question.Attribute, world, question.Who, isBase: false);

    internal override double Limit(in AttributeValue question, double value, WorldView world) =>
        _attributes.Limit(question.Attribute, world, question.Who, isBase: false, value);
}
