# Orders of a player

`PlayerOrders` is one way for all that a player orders, from the pointer, the keys, a window or a script. It asks the world, gives the reason if an order is refused, and keeps the last orders with what became of them, for the report of a fault.

```csharp
Refusal noOrdersNow = new("a window is open") { Kind = new("my_game:window-open") };
using PlayerOrders orders = new(new PlayerOrdersOptions { CheckAny = (_, _) => isWindowOpen ? noOrdersNow : null });
orders.Begin(world);

OrderReply reply = orders.Give(actorOrders.Walk, hero, new WalkOrder(new NavigationPlace(point), Speed: 5), new OrderGiving(By: Pointer, Press: OrderPress.Pressed));
if (reply.Refusal is { } why && !reply.IsRepeated)
{
    Tell(why);
}
```

- **Call `Begin`** for each new world, also after a load.
- **`Check`** asks without giving the order. A click asks it for each thing that it may mean, and gives the first that is not refused.
- **`CheckAny`** refuses all orders, such as in a cutscene. An answer in a talk is taken all the same.
- **`WhenEnded`** hears how each order ended, such as to say that no way leads there. That needs `World.Events.Deliver` after each step.

## The orders of the engine

| Order | Where | What it does |
|---|---|---|
| `ore:walk` | `ActorOrders.Walk` | Walks to a place |
| `ore:walk-together` | `FormationOrders.Walk` | Sends several to one point, each to a place of their own |
| `ore:steer` | `ActorOrders.Steer` | Goes in a direction while a stick or a key is held |
| `ore:stop` | `ActorOrders.Stop` | Ends what the player has ordered |
| `ore:wait` | `WaitOrders.Wait` | Waits for a step of somebody else, a state or a time |
| `ore:take-out` | `ActorOrders.TakeOut` | Takes a step out of the line that has not begun, or a wait, which then counts as done. Any other step that has begun is refused |
| `abilities:use` | `Abilities.UseOrder` | Uses an ability or an item |
| `abilities:use-bar` | `ActionBars.UseOrder` | Uses what is on a place of the action bar |
| `abilities:stop-repeating` | `Abilities.StopRepeatingOrder` | Finishes the use under way and repeats it no more |
| `things:use` | `Usables.UseOrder` | Goes to a thing and uses it |
| `items:pick-up`, `items:hand-over` | `ItemOrders` | Goes to an item, or brings one to somebody |
| `items:move` | `ItemOrders.Move` | Moves items at once |
| `items:act` | `ItemActions.Give` | Does an action of a window, such as putting on |
| `dialogue:talk`, `dialogue:go-on` | `Conversations` | Talks to somebody, and goes on or answers |

A walk to a point without a way, such as a roof, is refused. To go as near as there is a way, ask `WorldView.TryFindNearestReachable` first and order the walk to what it finds.

## Buttons that stay pressed

Give the order in each frame while the button is held, with its `OrderPress`:

| Press | When | What happens |
|---|---|---|
| `Pressed` | The button goes down, or there is none | The world is asked |
| `Held` | Each frame after that | The world is asked again only when that is worth it, such as after the pointer has moved |
| `LetGo` | The button goes up | A walk goes to where the pointer is now, and steering ends |

All of one press is one line in the list. `IsRepeated` is false for its first refusal only, so a sound plays once. When a button is let go, name whoever was told when it was pressed, since somebody else may lead by then.

## Abilities that repeat

The order to use an ability with [`repeats`](../content/abilities.md) waits for its cooldown between two uses. If its user cannot pay for the next one, it ends as refused. With `WaitsForPrice` of `AbilityOrder` or `BarOrder` it waits for that too:

- They stay where they stand, look again every `AbilityOptions.PriceWaitSeconds`, and go on with the same target once they can pay.
- It waits for amounts, in `costs` and `spends`. Items that are used up and all other refusals end it, and so does whatever ends an order.
- If another order is to come after it, it ends in place of waiting. An attack goes on before a [step](#one-after-the-other) until its target is dead, so there it waits, unless `OrderOptions.RepeatsBeforeAStep` is false.
- A new order is refused if its user cannot pay, unless it only turns the same ability to another target.

## One after the other

With `IsAdded` an order becomes a step after those that were given, and not in place of them: "walk to the ledge, freeze the ogre, drink".

- **Two checks.** When a step is added, only what can never work is refused, such as a target that is gone. Range, costs and cooldowns are asked when its turn comes.
- **If a step fails,** those after it end with `ore:step-before-failed`. One whose target was lost, such as an enemy whom somebody else has killed, is left out. `OrderOptions.WhenAStepFails` can leave out every step that fails.
- **An order without `IsAdded`** ends all steps, and so do `ore:stop`, death, and a claim with `ClaimOptions.EndsSteps`.
- **At most eight** orders are in a line, or `OrderOptions.MostSteps`.

A wait lets two act together: the fighter goes to the ogre, waits until the mage has frozen it, and strikes. `WaitFor` makes what is waited for: `Step`, `Status`, `Condition` or `Seconds`. A step of somebody else is done when it has its effect, so an arrow has to hit. A wait fails after `MostSeconds`.

## Showing a plan

`LinePreview` says what is likely to come of a line: where somebody stands after each step, how long it takes, what it costs and why it would be refused. Call `Update` in each frame of a pause. It works something out only when the world has changed.

`StepPreview.Unforeseen` says what cannot be known, such as a target that walks. Show a refusal as a doubt if it has `AmountReturns`, `CoolsDown`, `WayMayOpen` or `WaitsForOther`. The preview knows nothing of harm on the way or of others who stand in it.

## An order of your own

An order that lasts is a [rule](rules.md) in the line of orders. This one rests for some seconds:

```csharp
public sealed record Resting(float Seconds) : RuleParameters;

public sealed class RestingRule(StackId line) : Rule<Resting>
{
    private readonly StackId _line = line;

    protected override float GetDuration(Resting parameters) => parameters.Seconds;

    protected override StackId? GetStack(Resting parameters) => _line;

    protected override Lifetime? GetLifetime(Resting parameters) => Lifetime.UntilDown;
}

public readonly record struct RestOrder(float Seconds)
{
    public bool IsAdded { get; init; }
}

public sealed class RestOrders() : RuleOrderKind<RestOrder>(new DefinitionId("my_game:rest"))
{
    protected override Refusal? TryMake(WorldView world, EntityId who, in RestOrder order, out Attach attach)
    {
        attach = new Attach(who, new Resting(order.Seconds)) { Placing = order.IsAdded ? Placing.AsStep : Placing.Replace };
        return null;
    }

    protected override OrderNote Describe(WorldView world, in RestOrder order) => new(Number: order.Seconds);
}
```

The rule returns the line of `OrderOptions`, so that other orders take its place or wait for it. `Lifetime.UntilDown` ends it when its owner goes down.

```csharp
StackId line = new("orders") { IsLine = true };
ActorOrders actorOrders = setup.Rules.AddOrders(new OrderOptions { Line = line });
setup.Rules.AddRule("my_game:resting", 1, new RestingRule(line));
```

```csharp
RestOrders rest = new();
orders.Give(rest, hero, new RestOrder(Seconds: 2) { IsAdded = true });
```

- An order that attaches no rule derives from `OrderKind<TOrder>`.
- For a preview, the rule implements `IPreviewStep<TParameters>`. If a step under way may be taken out, as a wait may, its parameters implement `ITakenOutAnyTime`.

## When something goes wrong

Let a key write a report with three things, and a fault can be found later:

- the list, with `PlayerOrders.WriteTo`. `Note` adds a line that is no order, such as which window was opened
- two [full copies](world.md#a-full-copy) of the world: one of the moment, and one from some minutes before, from which the orders can be given again
- the build and the version of the content, from `GameSetup.Head`

## Orders of a script

`ScriptedPlayer` plays a game by orders, such as to check that a quest can be finished. Each `ScriptedStep` has an order, which is given anew until its goal `IsReached`, and `GiveMeanwhile` answers in talks. Call `Update` once for each step of the world. A step ends as `Stuck` when its orders keep failing for the same reason, and `WriteTo` tells which.
