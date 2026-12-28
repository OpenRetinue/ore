// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <summary>Asks for a rule to be attached. Rules of the owner, of the source and of the world can refuse it through
/// <see cref="IRefuse{TRequest}"/>.</summary>
/// <param name="Owner">What to attach it to.</param>
/// <param name="Parameters">The parameters, whose type names the rule.</param>
public readonly record struct Attach(EntityId Owner, RuleParameters Parameters)
{
    /// <summary>Who attaches it, or the default for nobody. If this is null, it follows from the rule that asks. What that rule
    /// attaches to its own owner comes from its own source. What it attaches to others comes from its owner if that has life,
    /// and otherwise from its source or else from its owner, so a fire that an arrow lays names the archer. Rules of the world
    /// and the game itself attach for nobody. Whoever is asked finds it filled in.</summary>
    public EntityId? Source { get; init; }

    /// <summary>The ability that it comes from, or the default for none. What a rule attaches comes from the ability of that rule if this names none, see
    /// <see cref="WorldView.GetAbility"/>.</summary>
    public DefinitionId Ability { get; init; }

    /// <summary>What it is bound to, or null for nothing. It ends when one of them ends, dies or is removed.</summary>
    public IReadOnlyList<EntityId>? BoundTo { get; init; }

    /// <summary>The volume that the owner has to be in, or the default for none. It is refused if they are not inside, and ends when they
    /// leave. One that is renewed keeps the volume that it has.</summary>
    public EntityId WhileInside { get; init; }

    /// <summary>Whether it ends with the rule that asks.</summary>
    public Lasts Lasts { get; init; }

    /// <summary>Where it goes if its stack is a line.</summary>
    public Placing Placing { get; init; }

    /// <summary>Whether it lasts as <see cref="Rule{TParameters}.IsLasting"/> says, although the rule does not say so itself, such as a blessing for good by a
    /// rule that also serves for one of ten seconds.</summary>
    public bool IsLasting { get; init; }

    internal ClaimSet Claims { get; init; }

    /// <summary>The skill that gives it, without which it sleeps, or the default for none.</summary>
    internal DefinitionId GivenBy { get; init; }

    internal EntityId Use { get; init; }

    /// <summary>The rule that asks, or the default for the game.</summary>
    internal EntityId Asker { get; init; }

    /// <summary>Whether it is one of the rules that an entity is created with.</summary>
    internal bool IsOfNewEntity { get; init; }
}
