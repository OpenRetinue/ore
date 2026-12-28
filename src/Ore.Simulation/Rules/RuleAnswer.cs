// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <summary>One use of a rule while it is asked something. It can read, but not ask for changes. What it uses up for its
/// answer is applied together with the operation, and forgotten if that is refused or was only asked about.</summary>
public readonly ref struct RuleAnswer
{
    private readonly RuleQuestions _questions;
    private readonly AttachedRule _attached;

    internal RuleAnswer(RuleQuestions questions, WorldView world, EntityId id, EntityId owner, AttachedRule attached)
    {
        _questions = questions;
        _attached = attached;
        World = world;
        Id = id;
        Owner = owner;
    }

    /// <summary>This use of the rule.</summary>
    public EntityId Id { get; }

    /// <summary>What the rule is attached to.</summary>
    public EntityId Owner { get; }

    /// <inheritdoc cref="RuleContext.Wearer"/>
    public EntityId Wearer => World.ActsFor(Owner);

    /// <inheritdoc cref="RuleContext.Source"/>
    public EntityId Source => World.GetSource(Id);

    /// <summary>Reads the state of the world.</summary>
    public WorldView World { get; }

    internal RuleParameters Parameters => _attached.Parameters;

    /// <summary>Ends this use of the rule once the operation was told. It is not asked anything else for the same operation.</summary>
    public void EndIfApplied() => _questions.UseUp(Id);

    /// <summary>What the owner has left of an amount, after what was paid for earlier answers to the same operation. If the owner has no
    /// such amount, this is what whoever wears it has left, or 0.</summary>
    public double GetLeft(Amount amount) => _questions.GetLeft(PayerOf(amount), amount);

    /// <summary>Pays from an amount that the owner has, or else whoever wears it, if the operation that the rule is asked about is applied.</summary>
    /// <param name="amount">Any amount but life.</param>
    /// <param name="most">How much to pay. If less is left, only that is paid.</param>
    /// <returns>What is paid.</returns>
    /// <exception cref="ArgumentException">It is life, or less than 0 is to be paid.</exception>
    public double PayIfApplied(Amount amount, double most) => _questions.Pay(PayerOf(amount), amount, most);

    /// <summary>What somebody else has left of an amount, such as whoever gave the rule, or 0 if they have no such amount.</summary>
    public double GetLeft(EntityId who, Amount amount) => _questions.GetLeft(who, amount);

    /// <summary>Has somebody else pay, such as whoever gave the rule, as in <see cref="PayIfApplied(Amount, double)"/>.</summary>
    /// <param name="who">Who pays.</param>
    /// <param name="amount">Any amount but life.</param>
    /// <param name="most">How much to pay. If less is left, only that is paid.</param>
    /// <returns>What is paid.</returns>
    /// <exception cref="ArgumentException">It is life, or less than 0 is to be paid.</exception>
    public double PayIfApplied(EntityId who, Amount amount, double most) => _questions.Pay(who, amount, most);

    private EntityId PayerOf(Amount amount) => World.Has(Owner, amount) ? Owner : Wearer;

    internal TState GetState<TState>()
        where TState : struct => _questions.GetState(Id, (StateKind<TState>)_attached.Declaration.State!);

    internal void SetStateIfApplied<TState>(in TState state)
        where TState : struct => _questions.SetState(Id, (StateKind<TState>)_attached.Declaration.State!, state);
}
