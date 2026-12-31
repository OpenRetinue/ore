# The setup of a game

A game has only the parts that it adds to its `GameSetup`. A content folder without its call is not read. A rule or a command without its call is reported as unknown when the game starts. [`GameRules.cs`](../../examples/DemoGame/GameRules.cs) of the demo game shows the usual calls in an order that works.

## Which call adds what

Calls that begin with `Rules.` belong to `setup.Rules`, and all others to `setup`. Folders are those of the [content](../content/index.md#folders). [Facts](../content/facts.md) need no call.

A claim, as in the tables below, is what a rule holds on an entity under a name, such as a stun. See [sleep and holds](rules.md#sleep-and-holds).

### People and fights

| Call | Folders | Rules and commands of the content |
|---|---|---|
| `AddEntities` | `entities`, `loot` | `spawn`, `drop_loot`, `give_item`, `take_item` |
| `AddAttributes` | `attributes` | `attributes:change`, `growth:on-level`, `gain_experience` |
| `AddEarning` | | `growth:share`, `share_experience` |
| `AddAmounts` | `amounts` | `amounts:fill`, `fill` |
| `AddSlowTime` | | `ore:slow-time` |
| `Rules.AddLife` | | the amount `life`, `ore:invulnerable` |
| `AddLifeEffects` | | `ore:harm-over-time`, `ore:heal-over-time`, `ore:absorbs`, `ore:shares-harm`, `harm`, `heal` |
| `AddLifeRegaining` | `combat/life.json` | |
| `AddHarmKinds`, for `AddLife` | `harm` | |
| `AddBlowSteps`, for `AddLife` | `combat/blows.json` | |
| `AddFallHarm` | `combat/falls.json` | |
| `AddHarmBonuses` | | `ore:harm-bonus`, `ore:weapon-harm`, `ore:weapon-number` |
| `AddHolds`, with claims of `Rules.AddClaim` | | `ore:hold` |
| `AddStatuses` | `statuses` | `statuses:active`, `give_status`, `end_status` |
| `AddAbilities` | `abilities` | those that begin with `abilities:`, `use` |
| `AddActionBars` | | `abilities:bar` |
| `Rules.AddProjectiles` | | `projectile` of an entity, for shots |
| `AddClipHitboxes` | `hitboxes` | |
| `AddRagdolls` | `skeletons`, `poses` | `ore:ragdoll` |
| `AddKnockDown` | | `knock_down` |
| `AddStaging` | | the shots and [props](../content/props.md) of scenes |

### Movement and groups

| Call | Folders | Rules and commands of the content |
|---|---|---|
| `Rules.AddMovement` | | `ore:walk`, `ore:steer`, `ore:face`, `ore:jump`, `ore:fling`, `ore:push`, `ore:lift`, `ore:let-fall`, `ore:hover` |
| `AddTerrains`, for `AddMovement` | `terrains` | |
| `Rules.AddOrders` | | `ore:move-to`, `ore:gather`, `ore:approach-style` |
| `AddOrderCommands` | | `ore:animate`, `ore:turn-to`, `ore:jump-to`, `ore:remove`, and commands such as `walk`, `put` and `push` |
| `AddWaitOrders` | | |
| `Rules.AddGroups` | | `isGroup` of an entity |
| `AddBelonging` | | `groups:belongs` |
| `AddDefeats` | | `groups:defeat` |
| `Rules.AddFormations` | | `ore:formation` |
| `Rules.AddControl` | | `ore:controlled` |
| `AddRoster` | | `roster:limits`, `recruit`, `dismiss`, `rejoin` |
| `AddStances` | `stances` | `stances:offered`, `stances:chosen`, `stance` |

### Minds

| Call | Folders | Rules and commands of the content |
|---|---|---|
| `Rules.AddAwareness` | | `ai:sight`, `ai:shared-awareness` |
| `Rules.AddSignalOnSight` | | `ai:signal-on-sight` |
| `Rules.AddKnowsStarter` | | `ai:knows-starter` |
| `AddBrain` | | `ai:brain` with its choices, and all of `ai:` that no other call has |
| `AddThreat` | | `ai:threat`, `ai:threat-bonus`, `change_threat` |
| `AddMoods` | `moods` | `ai:mood`, `change_mood` |
| `AddRoutines` | | `ai:routine`, `in_place` |
| `AddFindingPacks` | | `ai:finds-pack` |
| `AddFacingEnemies` | | `ai:faces-enemy` |

### Items

| Call | Folders | Rules and commands of the content |
|---|---|---|
| `Rules.AddItems` | | `isItem` of an entity |
| `AddEquipment` | `equipment` | |
| `AddHands` | `items/hands.json` | |
| `AddModifiers` | `modifiers`, `rarities` | `upgrade_item` |
| `AddItemSets` | `item_sets` | `itemSet` of an entity |
| `AddStores` | | `items:store`, `items:draw-stock` |
| `Rules.AddPickingUp`, `Rules.AddHandingOver` | | |

### Places and story

| Call | Folders | Rules and commands of the content |
|---|---|---|
| `AddLevels` | `levels` | |
| `Rules.AddVolumes` | | `volume` of an entity or a thing |
| `AddMechanisms` | | `things:mechanism`, `things:blocks`, `things:spills`, `things:platform`, `things:ground`, `things:affects`, `move` |
| `AddUsables` | | `things:usable`, `lock`, `unlock` |
| `AddClocks` | | `things:cooldown`, `things:end-cooldowns`, `things:cycle`, `end_cooldowns`, `start`, `stop` |
| `AddHiding` | | `things:hidden`, `hide`, `show` |
| `AddSpawners` | | `entities:spawner`, `spawn_from`, `start_by`, `bring` |
| `AddTransient` | | `entities:transient` |
| `AddPieces` | `pieces` | `regions:exit`, `regions:keeps-awake` |
| `AddArrivals` | `arrivals` | |
| `AddExploration` | | `uncover` |
| `AddWorldClock` | | `hour`, `day`, `day_part`, `pass_time`, `pass_time_until`, `set_hour`, `start_clock`, `stop_clock` |
| `AddTriggers` | `triggers` | `turn_on`, `turn_off`, `signal` |
| `AddQuests` | `quests` | |
| `AddScenes` | `scenes`, `shots`, `lights`, `timelines` | `play`, `stop_scene` |
| `AddYarnTalks`, for `AddConversations` | `talks` | |
| `AddConversations` | | `talk` |

### What is seen and heard

| Call | Folders | Rules and commands of the content |
|---|---|---|
| `AddBodies` | `bodies` | |
| `AddCues` | `cues` | |
| `AddPlacedCues` | | `things:cue` |
| `AddSounds` | | `play_sound` |
| `AddCameraShakes` | | `shake_camera` |
| `AddMapPictures` | `maps` | |

## The order of the calls

- Most calls take what others return, and so come after them. A call that needs another one first throws and says so.
- `AddMovement` comes before `AddOrders`, and `AddGroups` before all that has to do with groups.
- Read content only after `TryBuild`. A catalog, which holds the definitions of one kind by id, is empty before.
- Declare the facts that code reads or sets with `setup.Facts.Add`, and all others in content.
- What has to be done once all content is loaded goes into `AddLastStep`. These steps run one after the other.
- `TryBuild` works on several threads. The `check` of `Content.AddDefinitions`, the `findFault` of a command, `EntityOptions.GetStates` and your own `IContentFiles`, converters and record constructors are called on many at once, so they change nothing that another call uses. The problems have the same order each time.

## Movement

`MovementOptions` needs the kinds of walkers and the settings of a walk, as in [the first program](getting-started.md#the-program).

A layer is a bit of a number, and the game decides what each bit means, such as 1 for a floor and 2 for shallow water.

| Field | Of | Meaning |
|---|---|---|
| `TriangleLayers` | `NavigationGeometry` | The layers of each triangle of the ground. With 0 nobody walks on it, and it is in the way, such as a wall. |
| `StandingLayers` | `NavigationAgentType` | On which layers this kind of walker may stop. One shared bit is enough. |
| `PathLayers` | `NavigationAgentType` | Over which layers its paths may lead. |
| `Radius`, `Height` | `NavigationAgentType` | The size of the walker in metres. A body walks as the smallest kind that it fits in. |

`WalkSettings` say when a walk ends that does not come forward:

| Field | In the demo game | Meaning |
|---|---|---|
| `ArrivalMeters` | 0.05 | How near the goal the walk ends. |
| `NearGoalMeters` | 0.8 | How near the goal it may stop if somebody else is in the way. At least the radii of two walkers together. |
| `NearGoalSeconds` | 1 | After how long without coming nearer it stops there. |
| `LeastProgressMeters` | 0.05 | Coming nearer by less than this does not count. |
| `WaitSeconds` | 1 | How long a walker waits before it forces its way. |
| `ForceSeconds` | 1 | How long it forces its way before it waits again. |
| `StallSeconds` | 4 | After how long without coming nearer it gives up. More than `WaitSeconds` and `ForceSeconds` together. |
| `BlockedSeconds` | 10 | When it gives up since it has stayed within a metre of one place, whatever new ways it finds. More than `StallSeconds`. |

## Abilities

```csharp
Abilities = _setup.AddAbilities(new AbilityOptions
{
    Life = Life,
    Orders = Orders,
    Entities = Entities,
    Actions = new StackId("actions") { IsLine = true },
    GetSpeed = (_, _) => WalkSpeed,
    TargetKinds = new Dictionary<string, Func<WorldView, EntityId, EntityId, bool>>
    {
        ["enemy"] = IsEnemy,
        ["friend"] = (world, user, target) => !IsEnemy(world, user, target),
    },
});
```

| Field | Meaning |
|---|---|
| `Life`, `Orders`, `Entities` | What `AddLife`, `AddOrders` and `AddEntities` have returned. |
| `Actions` | The line in which the actions of somebody wait for each other. It is another one than that of the orders. |
| `GetSpeed` | How fast somebody goes to a target, in metres per second. |
| `GetHalfWidth` | Half of the width that somebody takes up in a fight, in metres, for a [range from the edges](../content/abilities.md#how-a-range-is-measured). Without it, it is the radius of their body. |
| `TargetKinds` | What `targets` of an [ability](../content/abilities.md#targets) can name, asked with the user and then the target. `self`, `anybody`, `dead`, `point` and `direction` are there already. |
| `Amounts` | Amounts that the game declares in code. Those of the folder `amounts` are known already. |
| `Conditions` | The claims that `stoppedBy` can name, such as a silence. |
| `GetWeapon` | The weapon in hand, for a blow without `harm` of its own. |

## The odds of a loot table

`LootOdds.Draw` draws from a [loot table](../content/loot.md) as the game does when somebody drops it, as often as you say, and counts what came. It needs no world, so call it after `TryBuild` in a test, or in a command of your own that prints the result:

```csharp
LootOdds odds = LootOdds.Draw(entities, new("bandit"), new LootOddsOptions
{
    Rolls = 100_000,
    Values = new Dictionary<string, float> { ["level"] = 5 },
});
Console.WriteLine(odds.ToText());

LootShare swords = odds.OfItem(new("sword")).Rolls;
Assert.AreEqual(0.15, swords.Share, 4 * swords.StandardError);
```

- **`Values`** has what the formulas and conditions of the table read, and the luck of `ModifierOptions`, each name as they write it: `level`, `killer.luck`, `base(level)`, `killer.holds(rusty_key)`. What is missing is named in an error. For a chest or a fall, `killer.luck` is 0.
- **`Seed`** gives the same result each time.
- **`KeepsFound`** lets [items that are found once](../content/item-modifiers.md#items-that-are-found-once) come only once in all rolls, as in a whole game. Otherwise each roll can give them. With it the rolls depend on each other, so the standard errors of these items do not count.
- **`StandardError`** is how far a share typically is from the true one by chance. For what never came in `n` rolls the true share can still be up to about `3 / n`.
- **The mean, least and most** of an item count only the rolls that gave it.
- **`Never`** lists what the table names, or finds by its marks, and never gave. With `levels` in an entry that includes items of other levels.
