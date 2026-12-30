# Writing a rule

A rule is something that somebody does, has or suffers: an order, a swing, a poison, the bonus of a ring. This page writes one, a wound that bleeds. Look first whether [a rule of the engine](../content/rules.md), a [status](../content/statuses.md) or an [ability](../content/abilities.md) does what you need without code.

## The example

Somebody loses life each second. Each further wound adds as much as the first and can make it last longer. Healing ends it, and whoever bleeds walks slower.

```csharp
using System.Text.Json.Serialization;
using Ore.Simulation.Actors;
using Ore.Simulation.Combat;
using Ore.Simulation.Movement;
using Ore.Simulation.Rules;

public sealed record Bleeding(double HarmPerSecond, float Seconds) : RuleParameters;

public readonly record struct BleedingState(int MoreWounds);

public enum BleedingTimer
{
    Beat,
}

public sealed class BleedingRule(Life life)
    : Rule<Bleeding, BleedingState>, IReactTo<Attached>, IReactToTimer<BleedingTimer>, IReactTo<Healed>, IContribute<MoveSpeed>
{
    private readonly Life _life = life;

    protected override float GetDuration(Bleeding parameters) => parameters.Seconds;

    protected override StackId? GetStack(Bleeding parameters) => new StackId("bleeding");

    protected override StackAnswer Meet(PresentRule present, in ArrivingRule<Bleeding> arriving)
    {
        present.TryGetState(out BleedingState state);
        return StackAnswer.Renew(Math.Max(present.TimeLeft, arriving.Duration)) with { State = new BleedingState(state.MoreWounds + 1) };
    }

    public void React(RuleContext rule, in Attached happened) => rule.StartTimer(BleedingTimer.Beat, 1, repeat: true);

    public void ReactToTimer(RuleContext rule, BleedingTimer timer, int times)
    {
        double harm = Parameters(rule).HarmPerSecond * (1 + State(rule).MoreWounds) * times;
        rule.Request(_life.Harm, new Harm(rule.Owner, harm) { Source = rule.Source }).MayBeRefused();
    }

    public void React(RuleContext rule, in Healed happened) => rule.End();

    public void Contribute(RuleAnswer rule, in MoveSpeed question, Role role, Contributions contributions) => contributions.Multiply(0.8);
}

[JsonSerializable(typeof(BleedingState))]
public sealed partial class MyGameForms : JsonSerializerContext;
```

Declare it with the setup, with a name and a version:

```csharp
using Ore.Simulation.Actors;
using Ore.Simulation.Attributes;

GameAttributes attributes = setup.AddAttributes();
Life life = setup.Rules.AddLife(attributes.AsValue<FullLife>("max_life", question => question.Of));
setup.Rules.AddRule("my_game:bleeding", 1, new BleedingRule(life), MyGameForms.Default.BleedingState);
```

A game then gives it with `world.Attach(victim, new Bleeding(HarmPerSecond: 2, Seconds: 5))`, and content with `{ "rule": "my_game:bleeding", "harmPerSecond": 2, "seconds": 5 }` wherever a [rule can be written](../content/rules.md#where-a-rule-is-written). Put the name of the game before the colon.

## Its parts

- **The parameters** are a record and say which rule it is. They never change. For a number that content can write wrongly, override `FindFault`, which is asked at load.
- **The rule** is one object for all worlds, so it has only read-only fields.
- **The state** is a struct with what one use of it remembers. It begins as its default, and `State(rule)` and `SetState(rule, ...)` read and change it. A rule without it derives from `Rule<TParameters>`.
- **Each use is an entity** with an owner, to which it is attached, and a source, who attached it.

To remember an entity in state, use a `WeakId` and ask `TryResolve` whether it is still there.

## Reacting

| To | Implement |
|---|---|
| What happens to the owner | `IReactTo<Struck>` |
| What the owner does to others | `IReactInRole<Struck, AsSource>` |
| What happens in the owner, a volume or the world | `IReactInRole<Died, AsPlace>` |
| What happens to a member of the owner, a group | `IReactInRole<Died, AsMember>` |
| What happens to somebody else | `rule.Watch(who)` and `IReactToWatched<Died>` |
| A time that has passed | `rule.StartTimer` and `IReactToTimer<TTimer>` |
| Every step | `IRunEachStep`, for the few rules that nothing else tells |

The rule itself hears `Attached`, `Renewed`, `FellAsleep`, `Awoke` and `Ended`. A rule that wants to stun with one blow in five reacts in the role of the source. With `IReactTo<Struck>` it would stun when its owner is struck.

## Asking for changes

A rule changes only its own state. For all else it asks, and the world checks the request, lands it after the call and tells everybody concerned.

- **What came of it** is told to `Then` and `IfRefused`. They hand over their own `RuleContext`, since a lambda cannot keep the one of the call. For a new entity, `Create` answers if it is called with `out` for the identifier.
- **A refusal goes into the log** unless `IfRefused` takes it or `MayBeRefused` says that it is nothing unusual. It is a warning. For what is often refused in play, such as harm, a strike, a move of items or attaching a rule, it is a line at the level Debug, unless the request was a mistake (`Refusal.IsMistake`).
- **Something that lasts,** such as an aura, is another rule or entity. `Lasts` says when it ends: with this rule (`WithRule`), also whenever this one falls asleep (`WhileAwake`), or not with it (`ByItself`). `WithRule` ends it too when this rule falls asleep because its owner died, its item is no longer in use, or a need or its `while` fails.
- **To end itself,** a rule calls `End()`, or `Fail(why)` if it could not do what it was for. Whoever attached it hears `StartedRuleEnded` with the reason.

## Contributing and refusing

- **`IContribute<T>`** adds to a value, such as `MoveSpeed` or `FullLife`: `Add` comes first, then `Scale`, whose shares add up, then `Multiply`. It is asked anew each time, so keep no result. An attribute from content is changed with [`attributes:change`](../content/attributes.md).
- **`IRefuse<T>`** forbids a request, such as `IRefuse<Harm>` for somebody whom nothing can harm.
- **Both are asked for everybody who takes part,** and `role` says which part the owner has. Whoever cannot be harmed refuses only if `role.IsTarget`, or they could not harm others either. The example needs no such question, since only one takes part in a `MoveSpeed`.
- **`Check`** says why the rule itself cannot begin. It is asked before the rule is attached, again when its turn comes in a line, and whenever a window wants to know, so it remembers nothing. It is not asked again once the rule has begun. What has to stop it later goes into `GetStoppedBy`, such as silence for a spell.

A rule that contributes to attributes names them with `INamesAttributes`. It is asked about no other attribute then, and those that it does not name stay kept when it comes and goes:

```csharp
using Ore.Content;
using Ore.Simulation.Attributes;
using Ore.Simulation.Rules;

public sealed record Enchantment(DefinitionReference<AttributeDefinition> Of, double Add) : RuleParameters;

public sealed class EnchantmentRule : Rule<Enchantment>, IContribute<AttributeValue>, INamesAttributes<Enchantment>
{
    public bool IsSteady => true;

    public void NameAttributes(Enchantment parameters, List<DefinitionId> attributes) => attributes.Add(parameters.Of.Id);

    public void Contribute(RuleAnswer rule, in AttributeValue question, Role role, Contributions contributions) => contributions.Add(Parameters(rule).Add);
}
```

With `IsSteady` the named attributes are kept too. Such a rule may read only its parameters and definitions, such as that of its item, and parts of a state that it notes with `WorldView.NoteRead`. Leave it out for a rule that reads anything else.

A bonus to full life that comes and goes is a rule that is attached and ended. If its state turned it off and on, life would come back from nothing.

## Several at once

Uses with the same `StackId` form a stack, and `Meet` decides about one that arrives: `KeepBoth`, `KeepPresent`, `Replace` or `Renew`. One that is renewed keeps its timers and its parameters. If the example used `Replace`, somebody who is wounded twice a second would never bleed, since each wound would start the timer anew.

- With `IsPerSource` each source has a stack of its own.
- With `GetStrength`, and `KeepBoth` as the answer of `Meet`, all stay and only the strongest is awake.
- With `IsLine` they wait for their turn, as [orders](orders.md) and actions do.

## Sleep and holds

A rule sleeps while

- its owner is away, or dead if the rule outlives that,
- its owner is an item that nobody uses, or a need of the item or skill fails,
- its own `while` fails, or a stronger one of its stack is awake.

Its timers and its duration stand still unless it says otherwise, and it hears nothing of what happens. Look at the world again on `Awoke`, since much can have changed. A rule that is attached asleep hears `Attached` when it first wakes, and no `Awoke` then.

What stops somebody is a claim, which the game declares with `AddClaim` and a rule makes in `GetClaims`. With `HoldsTarget`, as for a stun, orders pause, actions end and new orders are refused. All other rules go on, unless they say `SleepsWhileHeld`.

By default a rule ends with the death of its owner, and an action (`IAction`) when they go down. One with which the owner was created, or that stays awake while they are dead (`GetStaysAwakeWhile`), goes on until they are removed. `GetLifetime` says otherwise.

## What not to do in a step

- **Read no clock and no random numbers of your own.** Use timers and `rule.Random`, or a save goes on differently.
- **Change nothing outside** the world. Sounds, windows and nodes follow from the [events](world.md#events).
- **Make little garbage** in what runs in every step or for everybody. Ask with a list that is used again, and prefer an event or a timer to `IRunEachStep`.
- **Search ways and rooms sparingly.** `TryFindRoom` and `CanWalkTo` cost much more than a state.
- **Let work wait that many may want to do at once,** such as when all wake. Declare it once with `AddTurns`, and do it when `rule.TryTakeTurn` says so, or else ask again in the next step. At least 64 have their turn in a step, and nobody waits longer than 0.4 seconds, unless `RuleSchemaBuilder.Turns` says otherwise. Where each takes long, give `AddTurns` a smaller number than 64.
- **Draw no conclusions in the same call** from what was only asked for. The world has not changed yet.

The same holds for functions that a game hands over in options, such as `GetSpeed`: they read the state alone, and give the same answer for the same state.

## A place on a platform

A rule that remembers a place for longer than a step can keep it as a `KeptPlace`, which goes along with a platform. `RideBegan` and `RideEnded` tell a body, and whoever watches it, that its ride begins and is over. The `Velocity` of `RideEnded` is how fast the platform carried them last, such as to throw on whoever rides a cart that stops at once. For a place from before the platform was there, ask `happened.TryKeep(rule.World, place, out KeptPlace kept)`, which is false for a place that was not on the deck. `rule.World.Keep(place)` finds the platform on which a place lies, also one that stands at a stop, and `rule.World.TryKeepPlaceOf(who, out kept)` does so for where somebody stands. `rule.World.TryGetKeptPlace(kept, out NavigationPlace place)` tells where it is now, and is false once the platform is gone.

## A rule that lasts

A rule outlasts a visit to a region and is in a [save](world.md#saving) if `IsLasting` says so. Its parameters may then hold no entity, only names: a `WeakId` means nobody in another world, and the setup refuses it. Its state may hold one if the rule overrides `GetLasting` and leaves it out there. The same holds for a `KeptPlace`, for which `GetLasting` gives the place where it is. One that content gives is there again after a load, and gets its state back if it lasts. If it has ended, it stays away if it lasts or if `StaysEnded` says so.

Raise the version when the parameters, the state or the names of the timers change.

## Testing it

A world needs no window and no files, so a test makes one, steps it and looks. Set `ThrowsOnRuleError`, or an exception in a rule only goes into the log.

```csharp
_world.Attach(_victim, new Bleeding(HarmPerSecond: 2, Seconds: 5));
Run(seconds: 1.1f);
Assert.AreEqual(38, _world.View.Get(_victim, _life));

_world.Attach(_victim, new Bleeding(HarmPerSecond: 2, Seconds: 5));
Run(seconds: 1);
Assert.AreEqual(34, _world.View.Get(_victim, _life));

_world.Request(_life.Heal, new Heal(_victim, 1));
Run(seconds: 3);
Assert.AreEqual(35, _world.View.Get(_victim, _life));
```

A rule that works undisturbed is half tested. Run it also with its owner stunned, killed and revived, and away and back, and do the same to its target:

```csharp
_world.Attach(_victim, new Bleeding(HarmPerSecond: 2, Seconds: 5));
Run(seconds: 1.1f);
_world.Leave(_victim);
Run(seconds: 10);
_world.Return(_victim);
Run(seconds: 1);
Assert.AreEqual(36, _world.View.Get(_victim, _life));

_world.Request(_life.Kill, new Kill(_victim));
Run(seconds: 1);
Assert.IsNull(_world.View.FindParameters<Bleeding>(_victim));
```

For all that a rule waits for, ask what it does if that never comes. An order that waits for a walk needs an answer to a walk that fails.
