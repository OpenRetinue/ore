# The world and its saves

A `World` holds all that there is and happens. The game steps it, reads it through `World.View`, hears of it through `World.Events` and asks it for changes. A world is for one thread at a time.

## A step

`Step` lets time pass by one step. What was asked for before lands first, then everybody acts, moves and decides. The length of a step never changes for a world, so a game at double speed takes twice as many steps.

- `StepPaused` lands what was asked for while no time passes, such as an item that is moved in a pause.
- `Land` does so at once, outside a step.
- After a step that has thrown, `HasFaulted` is true and the world can no longer be used. A rule that throws does not do that: its exception is in `Errors` and in the log, and the others go on.

## Reading

`WorldView` answers questions and changes nothing, so a window can ask it in each frame. It finds somebody by name (`TryFind`), near a place (`FindNear`) or by a state (`FindWith`), and reads their life, place, group, rules and items. Finding methods fill a list that you give, so that you can use it again.

- **An `EntityId` can be of somebody who is gone.** Ask `Exists` before you read one that you kept. After a load all ids are others: keep the name.
- **`AsIf`** answers a question as if something were otherwise, such as the life with another ring.
- **`GetRevision(who)`** rises when somebody changes, so a window needs to draw only then. `Generation` differs for each world.
- **`GetVelocity`** is how fast somebody walks, such as for the pace of their feet, and `GetPlatformVelocity` how fast a platform carries them. Together they are how fast they move in the world.
- **`Explain`** lists what makes up a value, for a tooltip.

### What a weapon or an ability does

A tooltip asks the `Abilities` of the game, which answer with the numbers of real blows: of the weapon, the attributes and the rules of whoever would strike.

| Call | What it gives |
|---|---|
| `FindWeapons` | What each weapon in hand does |
| `FindBlows` | What each `strike` and `harms` of an ability does, by which way and how often it comes, and with `PerUse` how many a use makes in the mean if the swings of the weapon have several blows |
| `GetTimes` | The wind-up, what the use lasts and the recovery, without the swing that is drawn for a use |
| `GetSecondsBetweenUses` | The time from one use to the next, with all swings and their blows by their weights, and the cooldown |

```csharp
List<AbilityBlow> blows = [];
abilities.FindBlows(world.View, hero, slash, blows);
double? seconds = abilities.GetSecondsBetweenUses(world.View, hero, slash);
foreach (AbilityBlow blow in blows)
{
    if (blow is { Numbers: { } numbers, Times: { } times, Chance: { } chance } && seconds is { } pause)
    {
        lines.Add($"{numbers.GetMean():0.#} a blow, {numbers.GetMean() * times * chance * blow.PerUse / pause:0.#} a second");
    }
}
```

- **Null means that it is not known** without a use, such as harm that reads the `target`.
- `Parts` of the numbers has the bounds of each kind of harm, and `GetMeanByKind` its mean with the chances to hit and to be critical. What the target avoids, resists or takes off with armour is not in it, nor is an `ore:harm-bonus`.
- **Nothing is added up.** How many shots strike the same target, and who stands in an area, is for the game to say. `AtEdge` is the share that is left at the edge of an area.
- With `"weapons": "alternate"` it is the weapon whose turn is next, and with `all` there is one entry for each.

For an item that is not worn, plan how it would be put on and ask as if that was done:

```csharp
List<ItemMove> moves = [];
if (equipment.Plan(world.View, hero, axe, moves) is null)
{
    world.View.AsIf(new AsIf { Moves = moves }, view =>
    {
        abilities.FindBlows(view, hero, slash, blows);
        return blows.Count;
    });
}
```

The [item sets](../content/item-sets.md) count in it as they would. `ItemSets.CountWorn` says how many pieces of one somebody wears, also 0, and `GetPieces` of what `AddItemSets` gave lists them all, each with the items that are it:

```csharp
int worn = world.View.AsIf(new AsIf { Moves = moves }, view => ItemSets.CountWorn(view, hero, wolf));
lines.Add($"{worn} of {itemSets.GetPieces(wolf).Count} worn");
```

## Events

An event says what happened, such as `Died`, `LifeChanged` or `WalkEnded`. Listen once for each world, and call `Deliver` after each step:

```csharp
world.Events.Listen<Died>(told =>
{
    if (told.Event.Source == hero)
    {
        world.SetFact(new SetFact(beaten, world.View.GetFact(beaten) + 1));
    }
});
```

A handler may ask for something, which lands in the next step. What belongs to the state of the world is better done by a [rule](rules.md) or a [trigger](../content/triggers.md), since a save knows nothing of handlers.

### What comes to lie on the ground

`LootDropped` tells what somebody has left who died, what the command `drop_loot` draws, and what falls out of a chest or a barrel with [`things:spills`](../content/thing-platforms.md#thingsspills). It has `From`, `For` and the `Items`.

- It is told once for all items, when they lie there, and not if there are none. What stays in a chest, or was taken in the same step, is not in it.
- **`For`** is whoever killed, opened or broke it, or whom the command names. It is nobody if a trigger opened the chest.
- An item never joins a pile that lies there already, so each of the `Items` is new or was in the chest.
- A [rule](rules.md#reacting) of whoever left them hears it by itself, one of whoever they are for as `AsSource`, and one of their groups as `AsMember`.

## Things that a game adds to a level

`RegionOptions.AddedThings` adds things to a region beside what its level places, such as people who are others in each new game:

```csharp
RegionOptions options = new()
{
    Awake = ReachShape.Round(30),
    Regions = reach,
    AddedThings = (view, region) => region == "yard" && view.GetFact(seed) % 2 == 1
        ? [new PlacedThing(new("yard_guest"), new Vector3(6, 0, 4), new(entities.Find(new("person"))!), respawnChance: 0.2f)] : [],
};
```

- **They live as the things of a level do:** made when somebody comes near, kept as they were left, and gone for good or back again as their own `respawnChance` says. See [what a game does with a level](../content/levels.md#what-a-game-does-with-a-level).
- **It is asked once in a world for each region,** when the region has come and the world has made a step. Set a seed right after `new World`, before the first `Step`, and it can be read here. A region is not ready before that, also behind a loading screen.
- **After a load it is asked again,** as the `WorldRegions` are made, and has to answer the same. So read only what the world keeps, such as a fact, and draw nothing.
- **Each has a name of its own** and stands in a piece of the region. It is made from an entity that is no volume, and has the rules of that entity. What does not fit is reported and left out.
- Content cannot name them in commands, conditions or triggers.

## Asking for changes

A part of the engine has its requests as operations, such as `Life.Harm`, and the most common ones are methods of `World`, such as `MoveItems` and `SetFact`.

| Call | What it does |
|---|---|
| `Check` | Says why it would be refused now, or null, such as for a button that is grey |
| `Request` | Asks for it in the next step. The log tells of a refusal |
| `TryRequest` | Does it at once and gives the outcome or the refusal |

```csharp
if (!world.TryRequest(life.Harm, new Harm(bandit, 5), out _, out Refusal? refusal))
{
    Console.WriteLine(refusal.Reason);
}
```

A `Refusal` has a `Kind`, for words of your own in any language, and fields such as `Number` for the seconds that are left. [Refusals](../content/refusals.md) lists the kinds. What a player asks for goes through [`PlayerOrders`](orders.md).

## Facts

A fact is what the game wrote down, such as that somebody was met or how far a quest is. Content can read all facts, and every fact is in a save. What the world knows already, such as a death, needs none. [Facts](../content/facts.md) says how content declares them, and in code it is:

```csharp
_beaten = setup.Facts.Add(new FactDefinition(new DefinitionId("bandits_beaten"), FactType.Number));
```

A fact with `KeptBy` is only read: content that changes it is a problem, and `SetFact` is refused. An operation of whatever keeps it sets it with `OperationChanges.SetFact`.

## The hour and the day

`AddWorldClock` gives the worlds of a game [a clock](../content/clock.md). Give it to `TriggerOptions.Clock` too, for triggers that wait for an hour, and call its `Begin` for each new or loaded world, after that of the triggers.

```csharp
clock = setup.AddWorldClock(new ClockOptions
{
    MinutesPerDay = 48,
    StartsAt = 8,
    Parts = [new("morning", 6), new("day", 10), new("evening", 19), new("night", 21)],
});
```

| Call | What it does |
|---|---|
| `Read(view)` | The day, the hour and the part of the day now |
| `GetSecondsUntil(view, hour)` | How long it is until then, or null while the clock stands still |
| `Pass`, `Set`, `Turn` | The operations behind the commands, with `PassTime`, `SetHour` and `TurnClock` |
| `AddHour(hour)` | Has the clock tell `HourStruck` at this hour each day. Only while the game is set up |

`ClockChanged` tells the world of each jump, start and stop, such as for a screen that goes dark:

```csharp
world.Events.Listen<ClockChanged>(told =>
{
    if (told.Event is { How: ClockChange.Passed, From: var from, To: var to })
    {
        lines.Add($"From {from.Hour:0} on day {from.Day} to {to.Hour:0} on day {to.Day}");
    }
});
world.TryRequest(clock.Pass, new PassTime(world.Entity) { Until = 7 }, out _, out _);
```

- `HourStruck` comes also for an hour that a jump went beyond, once and in one of the next steps.
- To refuse a jump, such as in a fight, attach a rule with `IRefuse<PassTime>` to `world.Entity`. The commands ask it too.
- The time follows from the count of steps, so it is exact after any number of days. The length of a day is rounded to a whole step.

## People with a day of their own

`AddRoutines` adds the rule [`ai:routine`](../content/ai-brain.md#airoutine), by which people belong elsewhere at another hour. Call it after `AddBrain`, `AddLevels` and `AddWorldClock`.

```csharp
GameRoutines routines = setup.AddRoutines(brains, new RoutineOptions
{
    Clock = clock,
    Levels = levels,
    Regions = map,
    MayBeSeen = (view, point) => view.TryFind(new DefinitionId("ana"), out EntityId hero)
        && view.TryGetPlace(hero, out NavigationPlace own) && Vector3.Distance(own.Position, point) < 40,
});
```

- `MayBeSeen` says whether the player may see somebody at a point. Of those who sleep, or were left behind by a jump of the clock, whoever is out of sight and belongs out of sight is put there without a walk. Whoever is awake at an hour walks. Count what the camera of a scene shows too. The distance has to be at least that at which bodies are shown.
- `RegionOptions.Away` answers `DepartureDelay.Never` for people with a routine. Whoever is removed is made again only when somebody comes near their place in the level, wherever they belong at that hour. The log warns of it.
- A few are put in each step. While `WorldRegions.MostMadeInAStep` is `int.MaxValue`, as behind a loading screen, all are put at once.
- `RoutineOptions.Regions` is what `AddPieces` gave. With it, a place in another region than that of the person is a problem as the content loads.
- `GameRoutines.InPlace` is the fact `in_place`. `FactChanged` tells its actor when they arrive and when they leave.
- The hours of routines in the content strike by themselves. For a `Routine` that only code gives, call `AddHour` for each of its hours, or whoever sleeps goes there only when they wake.

## Saving

A `WaypointSave` keeps what lasts and is no picture of the moment. A fight, a walk or an effect that was on is not in it.

- **The party:** life and other amounts, facts, growth, items, who leads, and the rules that last. The dead stay dead.
- **The levels:** what is dead or gone, open or taken stays so. The living stand whole where the level places them. A thing, trigger or fact with `resetsOnLoad` is as new.
- **Scenes and talks:** one with somebody of the party refuses the save, and so does a scene that has their camera or needs one of them without a name of a level. A scene without the party [goes on where it was](../content/scene-runs.md#after-a-load), or begins from its first step with `resetsOnLoad`. It is lost if the `activator` that it needs has no such name.

```csharp
Party party = Party.Of(world.View, hero);
byte[] json = WaypointSave.Take(world, entities, party, arrival: new DefinitionId("gate")).ToJson();
```

- Call `world.TrySettle()` right before, between two steps. It lands and tells all that waits, and `Take` throws if something still does.
- `WaypointSave.Check(world, party)` says why now is a bad moment, such as a journey. A game adds its own reasons with `AddSaveCheck`.
- Give each member a name, or nothing in content finds them after the load.
- `Take` gives an object that no longer changes, so `ToJson` can run on another thread.
- The game writes the file, with its own name, picture and version. A save loads only with the content that wrote it. ORE does not check that, so to be sure compare `WaypointSave.Engine`, or a `SaveHead` that you keep with the save, with those of the game that runs.

## Loading

A load makes a new world from the content and lays the save over it. The regions of the world begin as for a new game, and the party arrives at the place that the save names:

```csharp
WaypointSave save = WaypointSave.FromJson(json);
world = save.World.CreateWorld(schema);
```

```csharp
party = save.Party.CreateIn(world, entities);
journeys.Bring(party.Members, save.Arrival);
regions.AddSource(party.Members[0]);
```

- `CreateWorld` and `CreateIn` throw an `InvalidDataException` if the save cannot be loaded, and its message says why.
- Between these two, make the `WorldRegions` and `Journeys` of the new world, and call `Begin` of the triggers, quests, orders and clock that you have. Listen to its events anew too.
- Call `CreateIn` before the regions have made anything. Its members come in the order of the save, so find the character of the player by name.
- Then step and update as always. The party stands there when `IsTravelling` is false.

### Another world with the same party

A party can go through several worlds of the same content, such as one for each difficulty. Say so when it comes into another world than the one that it left, also on its way back:

```csharp
party = save.Party.CreateIn(world, entities, isAnotherWorld: true);
```

- Make a `new World` the first time. Later use `CreateWorld` of the `WorldRecord` that you kept when the party left that world.
- Each world places its own items. One that was taken stays taken in that world.
- What the party holds loses its name, also in the reserve. Members and `Party.Things` keep theirs, and no level makes another with that name.
- An item without a name that is laid down is in the next save only if `RegionOptions.Lasts` says so.

An [attribute](../content/attributes.md) whose `is` reads a fact of the world, such as a higher first level in a harder world, follows the world that the party is in. Let members keep what they began with by a fact of their own:

```json
[{ "id": "tier", "type": "number", "default": 1 }, { "id": "began_in", "type": "number", "of": "actor" }]
```

```json
{ "id": "level", "is": "(owner.began_in > 0 ? owner.began_in : tier) > 1 ? 40 : 3" }
```

```csharp
world.SetFact(new SetFact(beganIn, world.View.GetFact(tier), hero));
```

- Set it on each who joins, before they can go into the reserve. Nothing changes for them in that world.
- It goes with them in every save. Whoever a level places has none, and begins as `tier` says.

## A journey to any place

`Journeys` leads to an [arrival](../content/arrivals.md), or to a place that was chosen in play, such as where somebody opened a way home:

```csharp
JourneyPlace opened = new(world.View.GetPlace(hero).Position, "yard");
journeys.TryBegin(hero, opened, out Refusal? why);
```

- If nobody can stand there any more, such as on a lift that has moved on, they come to the nearest ground of that region.
- ORE does not remember such places. Keep one among the parameters of a rule, and it is in the save with that.

## What a save keeps of your own

| What | How |
|---|---|
| A fact | Always, unless it has `resetsOnLoad` |
| A state | `isLasting` in `AddState` |
| A rule with its state | [`IsLasting`](rules.md#a-rule-that-lasts) |
| Anything else of a mechanism | `RuleSchemaBuilder.AddToSave` |

None of them may hold an entity, since it means nobody in the new world.

## A full copy

`World.CopyTo` copies everything, in the middle of a fight too, and `World.Load` goes on from there. It loads only in the same build with the same content, so it is for finding faults and not for players. `GameSetup.Head` names that build.
