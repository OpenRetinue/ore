// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Reflection;
using System.Text.Json;
using Ore.Content;
using Ore.Simulation.Orders;
using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <summary>A rule as a game declared it, with its name and how its uses are saved.</summary>
internal abstract class RuleDeclaration(string name, int version, Rule rule, StateKind? state)
{
    public string Name { get; } = name;

    /// <summary>Where it is among the declarations of its schema.</summary>
    public int Index { get; set; }

    public int Version { get; } = version;

    public Rule Rule { get; } = rule;

    /// <summary>The kind of its state, or null for a rule without state.</summary>
    public StateKind? State { get; } = state;

    /// <summary>What a change of a rule of this kind raises beside the rules of its owner, if anything.</summary>
    public ChangeAspect? Aspect { get; set; }

    /// <summary>The timers it reacts to, or null when it has none.</summary>
    public RuleTimers? Timers { get; } = RuleTimers.Of(rule);

    /// <summary>Whether it contributes to any value, and so maybe to a maximum.</summary>
    public bool Contributes { get; } = rule.GetType().GetInterfaces().Any(type =>
        type.IsGenericType && type.GetGenericTypeDefinition() == typeof(IContribute<>));

    /// <summary>Whether it contributes to nothing but attributes.</summary>
    public bool ContributesOnlyToAttributes { get; } = rule.GetType().GetInterfaces().All(type =>
        !type.IsGenericType || type.GetGenericTypeDefinition() != typeof(IContribute<>) || type.GenericTypeArguments[0].IsAssignableTo(typeof(IAttributeQuestion)));

    /// <summary>Whether a use names the attributes to which it contributes.</summary>
    public abstract bool NamesAttributes { get; }

    /// <summary>Whether what a use contributes to the attributes that it names depends on nothing but what <see cref="KeptValues"/> follows or is told of.</summary>
    public abstract bool IsSteady { get; }

    /// <summary>Asks whether a use ends for an order, or null if the rule is no action.</summary>
    public IAction? Action { get; } = rule as IAction;

    public bool IsPartOfOrder { get; } = rule is IPartOfOrder;

    public abstract Type ParametersType { get; }

    /// <summary>The name of a timer of this rule.</summary>
    /// <exception cref="InvalidOperationException">The rule does not react to it.</exception>
    public string NameOf<TTimer>(TTimer timer)
        where TTimer : struct, Enum =>
        (Timers as RuleTimers<TTimer>)?.NameOf(timer)
            ?? throw new InvalidOperationException($"The rule '{Name}' does not react to a timer '{timer}'.");

    /// <summary>Gives a new use of the rule its state.</summary>
    public virtual void AddState(EntityStore store, EntityId use)
    {
    }

    /// <summary>Whether a state is of the type that the rule has.</summary>
    public virtual bool FitsState(object state) => false;

    /// <summary>What lasts of the state of a use, in the saved form, or null if it has none.</summary>
    public virtual Func<JsonElement>? TakeLastingState(WorldView world, EntityStore store, EntityId use) => null;

    /// <summary>Whether what lasts of the state of a use is what a new one has.</summary>
    public virtual bool IsStateAsNew(WorldView world, EntityStore store, EntityId use) => true;

    public virtual void SetState(EntityStore store, EntityId use, object state) =>
        throw new InvalidOperationException($"The rule '{Name}' has no state.");

    public abstract StackId? GetStack(RuleParameters parameters);

    /// <summary>Why a use cannot begin, or null.</summary>
    public abstract Refusal? Check(RuleParameters parameters, EntityId owner, WorldView world);

    /// <summary>Why a use that waits as a step can never begin, or null.</summary>
    public abstract Refusal? CheckAhead(RuleParameters parameters, EntityId owner, WorldView world);

    /// <summary>Whether a use that has failed had only lost its target.</summary>
    public abstract bool HasLostTarget(RuleParameters parameters, EntityId owner, WorldView world);

    /// <summary>What a use says of itself as a step, or null if the rule does not say it.</summary>
    public abstract StepOutline? Preview(EntityId use, RuleParameters parameters, EntityId owner, WorldView world);

    public abstract string? FindFault(RuleParameters parameters);

    /// <summary>Where the rule was written.</summary>
    public abstract Assembly Code { get; }

    /// <summary>How strong a use is, or null if it does not compete.</summary>
    /// <param name="parameters">The parameters.</param>
    /// <param name="store">The storage.</param>
    /// <param name="use">The use, or the default for one that is not attached yet.</param>
    /// <param name="state">The state that it will have, or null for the one it has.</param>
    /// <exception cref="InvalidOperationException">It is not a number.</exception>
    public abstract double? GetStrength(RuleParameters parameters, EntityStore store, EntityId use, object? state);

    public abstract StackAnswer Meet(PresentRule present, RuleParameters arriving, EntityId source, EntityId asker);

    public abstract bool LeavesRoomFor(RuleParameters parameters, EntityId use, RuleParameters other, EntityId giver, WorldView world);

    /// <summary>How many seconds a use with these parameters lasts.</summary>
    /// <exception cref="ArgumentException">It is not a number.</exception>
    public abstract float GetDuration(RuleParameters parameters);

    /// <summary>How long a use with these parameters lives at most, or null for the default.</summary>
    public abstract Lifetime? GetLifetime(RuleParameters parameters);

    public abstract SleepReasons GetStaysAwakeWhile(RuleParameters parameters);

    public abstract bool SleepsWhileHeld(RuleParameters parameters);

    public abstract bool IsLasting(RuleParameters parameters);

    public abstract bool StaysEnded(RuleParameters parameters);

    /// <summary>Whether any use lasts, as far as the type of the rule tells.</summary>
    public abstract bool CanLast { get; }

    /// <summary>Whether <see cref="FindOnlyInPlay"/> has found something.</summary>
    public bool IsOnlyInPlay { get; internal set; }

    /// <summary>What a use has that means something in this world alone, so that it cannot be recorded, or null if there is nothing.</summary>
    public abstract string? FindOnlyInPlay(ContentReader reader);

    /// <summary>What a use claims when it is attached.</summary>
    public abstract void AddClaims(RuleParameters parameters, EntityId owner, ClaimList claims);

    public abstract IEnumerable<ClaimKind> GetStoppedBy(RuleParameters parameters);

    public abstract void NameAttributes(RuleParameters parameters, List<DefinitionId> attributes);

    public abstract bool DurationCountsWhileAsleep(RuleParameters parameters);

    public abstract void WriteParameters(Utf8JsonWriter writer, RuleParameters parameters);

    /// <summary>The parameters in their saved form.</summary>
    public JsonElement WriteParameters(RuleParameters parameters)
    {
        using MemoryStream json = new();
        using (Utf8JsonWriter writer = new(json))
        {
            WriteParameters(writer, parameters);
        }
        return JsonElement.Parse(json.ToArray());
    }

    /// <summary>Writes parameters in their saved form once it is asked to.</summary>
    public Func<JsonElement> WriteParametersLater(RuleParameters parameters) => () => WriteParameters(parameters);

    /// <summary>Whether two parameters of this rule are saved alike.</summary>
    public bool AreAlike(RuleParameters one, RuleParameters other) =>
        ReferenceEquals(one, other) || (one.GetType() == other.GetType() && JsonElement.DeepEquals(WriteParameters(one), WriteParameters(other)));

    /// <exception cref="JsonException">The parameters do not fit, or are of a version that cannot be read.</exception>
    public abstract RuleParameters ReadParameters(JsonElement saved, int version);

    /// <summary>Gives the references in parameters from a save their definitions.</summary>
    public abstract void Resolve(ContentCatalog content, RuleParameters parameters, List<ContentProblem> problems);

    /// <summary>Whether parameters refer to a definition.</summary>
    public abstract bool HasReference(RuleParameters parameters);
}
