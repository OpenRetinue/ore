# Changelog

This file follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and versions follow [Semantic Versioning](https://semver.org/). Before 1.0.0 the second number goes up for new features and for changes that break a game, and the third for fixes alone.

## Unreleased

### Added

- `whileAway` of a scene, with which it waits while the region of its people is asleep or not loaded, and goes on once they are back.
- `SceneDefinition.WhileAway`.

### Fixed

- A `hold` in a scene takes back somebody held from the start whose region was unloaded and loaded again meanwhile.
- A scene of a save at a waypoint that waits for its people is on: `play` of it is refused, `stop_scene` ends it, and `LevelScenes.IsOn` and `FindRunning` know it.

## 0.5.6 - 2027-01-02

### Upgrade notes

- Give `"afterLoad": "beginsAgain"` to each scene that has to begin from its first step after the load of a save at a waypoint, such as a fight that is written as a scene.

### Changed

- A scene that was on in a save at a waypoint goes on where it was, and no longer begins from its first step.
- A scene of such a save is dropped if somebody it needs is dead or gone for good.
- A walk with `effectTime` that begins late in a timeline, such as after a refusal, hurries to arrive in time.

### Added

- `afterLoad` of a scene, with which it begins from its first step after such a load, or is not on any more.
- `ICommandGiver.HearOfLasting`, `WorldRegions.IsGone`, `StagedProps.FindGoal`, `StagedProps.GetScale`, `BodyPlacement.FindAt` and `Abilities.IsPastWindUp`.

## 0.5.5 - 2027-01-01

### Upgrade notes

- Build all navigation meshes again.

### Changed

- `ShotOrigin` is a struct and no enum, so it cannot be a constant, such as in a `switch`.
- A game with abilities can have no fact or name `random` of its own.
- A door or gate closes around a crate or another body that closes the ground by `things:blocks`.

### Added

- `from` of a `shoot` can be a thing of a level or a point `[x, y, z]`.
- `prefers` of a `shoot` or a `chain` can read `random`, which is drawn for each who can be chosen.
- `WorldView.ClosesGround` says whether a body closes the ground where it stands.
- `Mechanism.GetSeconds` says how long a mechanism takes from one of its positions to another.
- `things:mechanism` and `things:platform` can have `moves`, which give single moves their own `seconds` and `easing`.
- A step of a scene that waits without a limit can have `noReport`, and is then not reported after 120 seconds.
- `PartyRecord.CreateIn` can have `isAnotherWorld`, with which the levels of that world place their own of the items that the party carries.

### Fixed

- Where a platform is away and a `things:ground` piece is present at the same place, a way leads from the ground beside it onto that piece.
- Where a platform and `things:ground` pieces take turns at one place, the deck of the platform also joins the ground beside it if it ends up to 10 cm before them.
- With an `AgentRadius` below 0.2, nobody stands in the air beside the deck of a platform that is away.

## 0.5.4 - 2027-01-01

### Changed

- `WorldRecord.Take` takes less time and makes much less garbage for things that are in the world and as new.

### Fixed

- The garbage collector no longer frees what the addon hands to Godot, such as the ground of a map, while Godot reads it, which could crash an exported game.

## 0.5.3 - 2026-12-31

### Upgrade notes

- Check triggers on `cleared` or on a death without a killer: actions that need the `activator` now act there too.

### Added

- A light can have `hours`: it goes through other lights in the course of a day, for the hour that `WorldLight.Hour` gives.
- `AddWorldClock` gives worlds an hour and a day: the names `hour`, `day` and `day_part`, and the commands `pass_time`, `pass_time_until`, `set_hour`, `start_clock` and `stop_clock`.
- The cause `hour` lets a trigger fire at an hour of each day, with `TriggerOptions.Clock`.
- `AddRoutines` gives people a day of their own: the rule `ai:routine` says where they belong at which hour, and the flag `in_place` whether they are there.
- `WorldView.CameInThisStep` tells whether something has just come into the world.
- `Levels.FindRules` finds the rules of a kind that content gives to a thing, and `Levels.LevelOf` the level that places it.
- `KeepsAwake.OnLoadedGround` keeps somebody awake without asking for a region or holding one.
- `WorldRegions.MakesAllAtOnce` tells whether everything is made at once, as behind a loading screen.
- The event `RegionLoaded` tells that the ground of a region is there.
- `FactDefinition.KeptBy` declares a fact that content and `SetFact` cannot change.

### Changed

- `WorldRecord.Take` costs what is in the world and what has changed since the last save, however large the content is.

### Fixed

- The `activator` of a trigger is kept if nobody makes its last cause happen, as with `cleared` or a death without a killer.
- Whoever is asleep and is put into a volume that is asleep too is inside it at once, and not only when both are awake.

## 0.5.2 - 2026-12-30

### Upgrade notes

- Write an `IGazeSource` of your own if those in a talk are to look at each other.
- Set `letsGoRadians` of a `gaze` to 2.1 if a body is to look as far round as before.

### Removed

- `TalkGaze`.

### Changed

- A head waits a moment before it turns to another target, and a large turn takes longer than a small one.
- A body lets go of what it looks at from 100 degrees to its side. It was 120.
- Bodies differ a little in when and how fast they turn their heads.

### Added

- `waitSeconds`, `lagSeconds`, `mostRadiansPerSecond` and `letsGoRadians` of `gaze` set for each body how its head turns.
- `BodyModel.GazeAt` and `GazeMotion.Step` take `isNew` for another target, for which the head waits.
- `GazeMotion` takes a `temper`, by which bodies of one kind differ.
- `TellOperation` can name a source of its event, by `getSource`.
- `PlainOperation` is a base for operations whose outcome is their request and that no rule replaces.
- `WorldView.FindAllHeld` finds what somebody holds with all that is inside bags.
- `RandomNumbers.ChooseByWeight` draws one of several by their weights.
- A `FactScope` from `FactScope.Rent` can be given back with `using`.
- `FactScope.Evaluate` and `FactScope.Holds` read a formula or a condition for its owner alone.
- `StateSnapshot.ToJson()` gives a save as bytes.
- `CommandCall.FindNumber` and `FindText` read an argument that content may leave out.
- `WorldView.GetOutermostHolder` tells who has something in the end, through all bags.
- `RuleContext.EndAttached` ends all rules of one kind that a rule has attached.

### Fixed

- Two `WorldHost` nodes in one tree no longer log an error, and the first keeps the seconds of the player right once the second has left.

## 0.5.1 - 2026-12-30

### Upgrade notes

- Rename the argument `turnsLeftFirst` of `FleeSearch.Find` to `turnsRightFirst` where you name it.
- Give `ai:avoid-telegraphs` a `speed` if your game sets neither `OrderOptions.GetSpeed` nor `BrainOptions.Abilities`.
- Give `loops` to each clip of `animate` that is to repeat and did so only by its animation in Godot.
- Look at your `FormationOptions.SpeedFactor`: the metres that it gets are more than before on ways that wind.

### Changed

- `FormationOptions.SpeedFactor` gets the difference of two ways along the ground. The way of the follower was a straight line.
- A party that boards a platform with `boards` stands around the middle of its deck.
- Whoever pays with `Payment.PaysWhatFits` pays the whole price, as documented, and what the receiver has no room for is lost. It stayed with the payer.
- The parameter `turnsLeftFirst` of `FleeSearch.Find` is called `turnsRightFirst`, which is what it does.
- `ai:avoid-telegraphs` without a `speed` is a problem at load if the game gives neither `OrderOptions.GetSpeed` nor `BrainOptions.Abilities`.
- A clip that loops only by its animation in Godot, and that neither the body nor content repeats, stops at its end. It began again.

### Added

- `gathersAt` in `boards` of `things:usable` lists places on the platform where the party stands.
- `SetLife.GetsUp` lets somebody who is down stand up with less life than `LifeSettings.WakesAt` asks for.

### Fixed

- Followers in a formation set off with their leader also on a way that winds.
- Followers in a formation go on following at once after a journey, after they were put elsewhere and after their leader was away.
- `MoveItems.Takes`, and with it `take_item`, asks whoever loses the items for room as a move does: a worn backpack stays if what it made room for would have no place, and what waits for a cell gets one.
- A `groups:defeat` that replaces another during a fall counts its own `seconds` from then on, and the group no longer falls for ever.
- `ChangeDefeat.Life` gets up those who are down also if it is below `LifeSettings.WakesAt` or `LeastLife`, as it does the dead.
- `shake_camera` and `animate` in a talk can have a variable for `strength`, `clip` or `seconds`. The load threw an exception.
- `end_cooldowns` with a `what` that cannot be an id is a problem at load. It threw an exception in play.
- Harm by what a foe has summoned trains armour and healing by the `worth` of that foe, and harm by a foe whom somebody controls by the `worth` of whoever controls it.
- Somebody who `learns` and has no life can gain experience. It threw an exception.
- A `level` of a loot entry that comes out below 0 counts as 0. Such an item could not be upgraded.
- A stage of a mood whose `until` comes to no finite number no longer breaks the rule of the mood.
- `ai:avoid-telegraphs` no longer walks on into a sign that appears on the rest of its way.
- `ai:forced-target` ends when its giver dies also if the owner does not know them.
- `ai:attack-threat` goes first for a forced target whom the actor knows only through its leader.
- A rank is refused for lack of points also if it costs them only once it is bought, or makes another bought rank dearer in other points.
- Whoever has left a group stays alone for `rejoinsAfter` of `ai:finds-pack` also if somebody else looks for a pack or they come back into the world.
- Many with `ai:finds-pack` who come back in one step no longer all look for a pack in the same steps.
- A group with `ai:shared-awareness` no longer forgets as soon as the member with the shortest `GetMemorySeconds`.
- `ai:flee` and `ai:avoid-telegraphs` no longer keep away from places where somebody lies dead.
- `IRagdollWorld.Hold` holds a body that is driven already as firmly as one that is driven afterwards.
- A timeline that is within itself by way of another one, of entries without a name or of `steps` is a problem when the content loads. The scene left its entries out.
- An `audioLevel` for several kinds begins at the level that each of them has, also if they were turned down one after the other.
- A talk that sets a fact of somebody reads the new value also by another role of the same person.
- A light with the id `Usual` is a problem when the content loads, as `usual` is.
- `play` in a talk can have a variable for `scene` together with an `origin`. The load threw an exception.
- `status:` without a valid id in the `while` of a cue is a problem when the content loads. The load threw an exception.
- What an amount has no room for stays on the pointer when an item that becomes that amount is laid down.
- `BodyClipReader` gives `Repeats` for a clip of `animate` with `loops`.
- Clips that a body repeats, such as those of `animate` with `loops`, begin again at their end also if their animation in Godot does not loop.
- Nobody looks at, or reaches for, the activator of a scene any more once they are removed from the world.
- A key that cannot be an id in the `values` of a status, the `numbers` of a weapon, the `rolls` of a modifier or the `rarity` of a loot entry is a problem when the content loads. The load threw an exception.
- `WorldLight` no longer throws in each frame if its `Sun` was freed before it first showed the light.

## 0.5.0 - 2026-12-30

### Upgrade notes

- Let these change nothing that another call uses, since a load calls them on several threads at once: the `check` of `ContentCatalog.AddDefinitions`, the `findFault` of `GameCommands.Add`, `EntityOptions.GetStates`, the functions of `ContentCatalog.AddNamesOf` and `AddFreeNames`, and your own `IContentFiles`, converters and record constructors.
- Lower the thresholds that you set for `height` in the harm of shots, delayed blows, chains and areas with a `speed`: on level ground it is 0, and was about 1.35 for a shot and 0.9 for the others. Check those for `distance` at close range.
- Pass a `BlowStart` to `CombatRules.CarryBonuses`, `HarmBonus.From`, `Strike.LeftFrom` and `HarmContext.LeftFrom`, made with `BlowStart.Of` for a blow that leaves somebody, and read the `Point` of what `Projectile.FindBlowOrigin` returns.
- Remove `BrainOptions.DelayByDistance`, and write `"newsDelay": { "freeMeters": 3, "secondsPerMeter": 0.015, "mostSeconds": 0.25 }` into each `ai:brain` that is to wait, with your own numbers.
- Pass `Rethink` the place of the friend of whom it is news as `HeardFrom`, or nothing, in place of the `Source`.

### Changed

- `CombatRules.CarryBonuses`, `HarmBonus.From`, `Strike.LeftFrom`, `HarmContext.LeftFrom` and `Projectile.FindBlowOrigin` have a `BlowStart` in place of a `Vector3`.
- `height` and `distance` in formulas of harm count from the ground under the user to that under the target also for shots, delayed blows, chains and areas with a `speed`.
- `BrainOptions.DelayByDistance` and `ReactionDelay` are gone. The delay is `newsDelay` of `ai:brain`, and counts the distance to the friend of whom an actor hears.
- `Rethink` has a `HeardFrom` in place of the `Source`.
- `holds` of a group and `equipment` of a group or of what has a `volume` are problems when the content loads. Such items were lost or fell to the ground.
- A `most` below the `least` in `ore:weapon-harm` no longer counts as the `least` of that rule. The bounds of all additions are added each for itself and compared once at the end.
- `WeaponHarm.Least` is a `Formula?` and no longer required.
- `WeaponNumbers.Swings` is a `WeaponSwings` with the list in `Own` or a `Name`, in place of a list.
- `SceneStep.Seconds` is a `JsonElement?` in place of a `float?`.
- `SwungBlow` begins with `Number`, which blow of the swing it is.
- A blow of a swing with `"weapon": "second"` takes no time if there is no second weapon as the use begins, and is not among `AbilityProgress.Blows` then, unless it is the first.
- `LoadReport.Tell` takes what the part that is done is called.
- `LoadProgress.InGame` adds up what the checks took on all threads, so in the stage `Check` its time can be longer than that of `Took`.
- Problems with the path `commands` are in the order of their texts.
- Folders are read, and definitions resolved and checked, on several threads, so content loads faster.
- The maxima of life and other amounts that come from the content take a fraction of the time when many rules are attached or end in one step.
- A gain of experience that raises no level works out and judges anew only what reads that experience.
- A number below 0 as `range.least` of an ability is a problem at load.
- A `value(name)` that the status does not have is a problem at load also in `ore:absorbs` and `ore:shares-harm`.
- `animate` with an empty `clip`, or with a constant `startAt` that is not within its `seconds`, is a problem at load.
- The dead cost no time in the steps in which amounts come back.

### Added

- `newsDelay` of `ai:brain` lets actors react the later to news of a friend the farther away that friend is, with `spreadSeconds` for a drawn part.
- `INamesAttributes<TParameters>` names the attributes to which a rule of the game contributes, and with `IsSteady` they are kept while it is attached.
- `WorldView.NoteRead` and `OperationChanges.SetList` with a `part` let values that read another part of a list stay kept when it changes.
- `LoadProgress.Part` and `PartTook` say which folder or step of a load was done last and how long it took.
- `swings` of a weapon can be a name, for which the definition of whoever strikes has a list in `weaponSwings`.
- `share` of `ore:weapon-harm` adds a share of the `harm` of the weapon itself.
- `leastAmount` of the mitigation step `share` is the least harm that is left, as an amount before resistance.

### Fixed

- `seconds` of a command in a scene can be a formula, as for the same command elsewhere.
- A rule that has asked for a change gets a `QuestionException` for an attribute that reads what changes, also if the attribute was asked before.
- An attribute that the game asks for while a world is loaded no longer stays at its value from before all items were there.
- `abilities:guarded` and `ore:shares-harm` of a status that somebody else renews belong to the new giver, so they end with that one and no longer with the one before.
- A status that is renewed counts the `times` of its `abilities:guarded` and the `shots` of its `abilities:deflects` anew.
- A shot that a body with `abilities:deflects` to `bounce` overtakes flies on and no longer back through that body.
- `Abilities.PlanGiving` counts a use under way for whoever it is aimed at, takes nothing more from an item whose use is paid for, and plans an ability that `spends` an amount once for each member.
- An `area` with `angle` and `speed` reaches whoever comes into its cone after the edge has passed beside it.
- An ability with `takesPlace` works if the formula of its `range.least` comes below 0, which counts as 0.
- A `timeline` that follows a `first` in the same line of a scene is played and no longer skipped.
- `alive_from` and `made_by` no longer give 0 after a load for a spawner that nobody has come near since.
- Whoever has `KeepsAwake` can travel to a region that is never there together with the one that they leave.
- `ore:lift`, `ore:ragdoll` and `ore:hold` end when a rule of the game refuses their effect, and no longer stay without one.
- `walk` with `seconds` no longer fails for whoever is faster by a rule or a terrain in a game without `OrderOptions.GetSpeed`.
- Followers whose place in the formation is right above or below them walk there.
- An order of a player for several together, such as a walk in formation, is refused to whoever is controlled by somebody else, as an order to them alone is.
- `ore:controlled` goes on when it is renewed while the one who controls is away and sure to come back.
- An ability with `lasts` whose own effect kills the `target` of its `until` goes over to its recovery at once.
- A modifier acts also if no rule of its item adds to a value, such as one that only reacts to blows.
- The `while` of a rule that also acts while nobody wears its item, such as `things:cue` on a torch, is followed then too.
- `knock_down` with a `height` of 0 no longer ends the world for a body whose hips are on the ground.
- Whoever is created with a rule under `while` that raises a maximum begins with all of it if the condition holds.
- Whoever is hurt just as life comes back to them no longer gets it if their `pause` has begun.
- A shot that a rule turns back from a closed door no longer ends a world without `WorldPhysics.Ground`.
- A volume rides on a platform that is turned if it fits on the deck as that lies, and one that is too large stays behind.
- `WorldView.Keep`, walks and `MoveTo` no longer keep a place on a platform that was removed in the same step.
- `PlayerOrders.Check` no longer refuses to wait for a step whose target is dead, which `Give` accepts.
- Nobody enters a volume that was sent to sleep earlier in the same step.
- `OperationChanges.SetFact` with the default of a fact that nobody has set no longer counts as a change in a record.

## 0.4.0 - 2026-12-29

### Upgrade notes

- Catch the `InvalidDataException` of `World.Load`, `WorldRecord.CreateWorld` and `PartyRecord.CreateIn`.
- Compare `SaveHead` or `WaypointSave.Engine` yourself if you want to be sure that a save fits the content.
- Remove `formerIds` from the content.
- Call `EntityDefinitions.Find` in place of `FindFormer`, and take the calls listed under "Removed" out of your code.
- Call `QuestLog.Begin(world)` on the class.
- Check each `else` of your rarities, which now also counts where the item level is too low.
- Build stored navigation meshes again if crates stand on your platforms.
- Compare `MadeItem.Rarity` with null in place of `default`.
- Write what you kept in an `ItemSet<TGift>` as an item set of the content.

### Removed

- `formerIds` of definitions. Content that has it is refused.
- `DefinitionCatalog.CurrentIdOf` and `WithCurrentIds`, `ContentCatalog.ResolveSaved`, `EntityDefinitions.FindFormer`, `FactNames.UseFormerIds`, `ItemModifiers.WithCurrentIds` and `Levels.CurrentIdOf`.
- `World.LoadProblems`, `LevelScenes.EndChanged`, `Conversations.EndChanged`, `SaveHead.Compare`, `SourceDifference` and `SourceChange`.
- `RuleSchemaBuilder.AddLoadCheck` and `LoadedState`.
- The refusal `scenes:content-changed`.
- `RarityChoice.Next`. `RarityChoice.InOrder` gives all rarities to try.
- `ItemSet<TGift>`, whose place the item sets of the content take.

### Changed

- `ProjectileAim.TryFindAhead` takes how fast a platform carries the target, from `WorldView.GetPlatformVelocity`.
- An entry with `fits` and `levels` finds its item first, and the level of that item decides which rarity it can have.
- A rarity that such an entry lists gives an item that names it also if the drawn level is below its `leastItemLevel`.
- A rarity whose `leastItemLevel` is too high for an item gives way to its `else`.
- `ItemRarity.Else` is a `RarityElse`, `RarityChoice.ForLevel` takes the random numbers, and `ItemModifiers.DrawRarity` takes the luck and gives a listed rarity whatever the level.
- A save loads only with the content that wrote it, and ORE neither checks nor adapts one of other content.
- `World.Load`, `WorldRecord.CreateWorld` and `PartyRecord.CreateIn` throw an `InvalidDataException` for whatever keeps a save from loading.
- `QuestLog.Begin` is static.
- A full save with an amount that the content no longer has is refused.
- A throw on a platform that is on the way ends where the ground of the deck does, so also at a hole. In a world with a navigator nobody is thrown along a deck without ground.
- A position on the deck of a platform that is on the way is a place on that deck for everybody, so whoever is on the landing can be put there, and a creature can be made there.
- A jump to a place on the deck of a platform that is on the way comes down at that place of the deck, wherever that is by then, and its fall counts from the deck if it began there.
- Whoever jumps, falls or is held by `ore:lift` belongs to the ground on which they come down. They come down on the deck also if its platform leaves meanwhile, and whoever is held higher than its volume goes along. `RideBegan` and `RideEnded` are told at the takeoff. If a `things:platform` is removed on the way, whoever was to land on it is put beside it like those who stand there.
- Whoever an `ore:lift` lets go above a platform on the way falls onto the deck, with the harm of the fall, and no longer stands there at once.
- An `ore:lift` in a world with platforms ends on the highest ground below, such as a deck that has come in meanwhile, however high the body is above it.
- `WorldView.CanWalkTo` with a distance of 0 is false between the deck of a platform that is on the way and other ground, and a walk to somebody there ends without a way.
- A walk that begins, or an `ore:move-to` that waits for its turn, leads to its place on a platform also if that has moved since the walk or order was given.
- On a platform that is on the way a walk goes to the goal with the shortest way on the deck, keeps its other goals and `Walk.ArrivesAt`, and chooses anew after the arrival.
- Followers who are walking to their place on the deck of a platform finish that walk when it leaves, also if their leader stands.
- An `ai:home` on a platform goes along with it also if its owner stays behind.
- The places of an `ore:formation` are laid anew if the platform on which the leader stands is removed at a stop.
- `WorldView.TryKeepPlaceOf` keeps a place on a platform that stands at a stop as one on its deck, so `KeptPlace.Platform` is set there too.
- With `takesPlace`, whoever is nearer to the target than their range strikes from where they stand and no longer walks out to it first.
- After `SubtreeFreeing.Add`, and after `RegionLoader` has let a region go, the scripts and bodies of a large scene go on for some frames. The scene is hidden at once as before.
- `RegionLoader.Update` lets go of at most one region.
- `RegionLoader.Begin` takes the scenes of the world before out of the tree.
- `SubtreeFreeing` and `RegionLoader` free a large scene without a C# object for each of its nodes.
- `MadeItem.Rarity` is a `DefinitionId?`, null for none, and `ItemModifiers.FindRarity` takes null.

### Added

- `firstAfter` of `ai:sight` and `ai:finds-pack` says when the first look comes, with 0 for at once.
- Item sets in the folder `item_sets`, with `GameSetup.AddItemSets` and `itemSet` of an item, give their wearer rules by the number of pieces worn, also in `WorldView.AsIf`. `ItemSets.CountWorn` counts them and `GetPieces` lists the pieces of a set. Items with the same `setPiece` are one piece.
- `blows` of a weapon swing let one use strike several times, each blow at its own moment, with its own hand and its own share of the harm.
- The mitigation `share` in `combat/blows.json`, `ShareStep` in code, leaves a share of the harm by a formula.
- `criticalFactor` of a `strike` with `harm` says what a critical blow multiplies that harm by.
- `every` beside the `over` of `harms` and `gives` sets the time between two beats.
- `beatsAtStart`, beside `over` and in `ore:harm-over-time` and `ore:heal-over-time`, lets the first beat come at once.
- `Abilities.FindBlows` and `GetSecondsBetweenUses` say what each blow of an ability would do and how often it can be used, and `BlowNumbers.GetMean` and `GetMeanByKind` what a blow does in the mean, such as for a tooltip.
- `LootOdds.Draw` draws from a loot table many times and gives the shares of what came, for a test or as a text in columns.
- `fillsFirst` of a rarity, `ItemRarity.FillsFirst` in code, says which slot its modifiers fill before the other.
- `"else": { "drawn": true }` of a rarity draws the one that takes its place.
- `leastDistance` of `ore:approach` says how near somebody may be to strike from where they stand.
- `range.from` of an ability measures its range between the `edges` of the bodies, as before, or between their `middles`.
- `AbilityOptions.GetHalfWidth` gives the width that somebody takes up for a range from the edges.
- `Abilities.GetRange` with a target tells the range from body to body, whichever way it is measured.
- `SubtreeFreeing.RemoveAll` takes all that is still being freed out of the tree at once.
- `AbilityWeighing.IgnoresPrice` weighs an ability as if it was ready and paid for.
- `MovementOptions.CarriesJumpers` lets a platform carry whoever jumps or falls onto its deck already in the air.
- `RideEnded.Velocity` tells how fast the platform carried the body last, also with its turning.
- `WorldView.Keep(place)` keeps a place on the platform where it lies, or else in the world.
- `IPlatform` marks the parameters of a rule of your own that makes its owner a platform.
- The rule `ore:weapon-harm` on an item, such as from a modifier, adds a part to the harm of the blows struck with that very item.
- The rule `ore:weapon-number` on an item adds to a number of that very weapon, which `user.weapon(name)` counts.
- `harm.weapon(name)` in a reaction reads a number of the weapon that struck. A game that asks for a blow itself gives them with `Strike.WeaponNumbers`.

### Fixed

- A lasting rule of an item that was never worn hears `Attached` once the item is worn in a world that took it over with a record.
- A shot with `leads` meets whoever stands or walks on a platform that is on the way.
- Attackers on a platform that turns keep their places on the deck and no longer walk around their target.
- `Levels.FindObstacles` also gives the boxes of what stands on a platform at each of its other stops, so the ground there is no longer built again as a crate arrives or leaves.
- On the deck of a platform that is on the way, `ore:steer` moves its owner, those who overlap part, others make way, and whoever is thrown into somebody comes out of them, if the deck has ground.
- A walk to a place on a deck without ground goes on to that place after the arrival, wherever the platform has gone.
- If a rule moves a platform in `StepPhase.RunningOrders`, whoever rides has the ground of the stop below them in the step in which it arrives.
- If a rule moves a platform in `StepPhase.RunningOrders`, whoever walks on its deck goes around the crates there also in the step in which it leaves.
- Whoever stands at the edge of a stop as the platform leaves or arrives goes onto the nearest ground at walking pace and is no longer put there in one step.
- Whoever stands at the edge of a deck that is on the way, beside its ground, can be steered and pushed along the edge.
- Whoever is held by `ore:lift` where a platform comes in below them and goes away again comes down on the floor and no longer below it.
- Whoever jumps or falls onto a deck comes down on the ground below and no longer stays in the air if its platform is removed meanwhile.
- `Abilities.TryGetProgress` counts the time of shots that leave one after the other in `Lasts` in every stage, so a body no longer plays the clip of such an ability twice.
- A wait for a step of somebody else no longer fails when that step uses an ability with `isImmediate`.
- A mood of a worn item hears of `friendDied` and `friendMood`, counts among the moods of its `kind`, and is found by `GameMoods.Find`.
- With `ai:abilities`, an actor attacks others if none of its abilities could be used on its forced target.
- A reaction to `filled` or `emptied` has as its target whoever attached `amounts:fill` or paid with `GameAmounts.Pay`.
- `Abilities.UseItem` and `ActionBars.Use` turn an ability of an item that repeats to another target during its cooldown.
- After a skip, whoever a timeline sends to an actor that the scene made, or together with one, stands where that leads.
- A trigger with `foundInside` and `empty` fires for each who is found.
- If several are found or leave at once, a trigger with `foundInside` or `left` takes them one after another, so what it does for the first counts for the next.
- Whoever stands on a platform that moves is drawn standing, without footsteps, and keeps the clips that last.
- `MapGround` and `MapView` load a picture and the shader again without an error in the log, and a `MapGround` that is freed during a load leaves no picture in memory.
- `DrawnPicker` and `ScenePicker` find a thing that moves, such as on a platform, where it is drawn.
- When a part of a region fails in `Attach`, `RegionLoader` detaches the others and discards what was prepared, also if one of them fails in `Detach` or the world has stopped, and throws the first error on.
- A body that falls again in the frame in which it stood up is no longer turned twice in that frame.
- `TalkGaze` and the cameras of scenes no longer keep the world before a load in memory.
- A platform that leaves while nobody is near takes along the items and volumes that sleep on it.
- A body with `things:blocks` that loses the ground of a platform, or of a floor that goes, comes to the nearest open ground.
- `WorldView.AsIf` counts what modifiers give an item that nobody has worn yet.
- A world with an item that was made without a rarity can be saved.
- A world in which a `signal` with `whenAwake` waits that somebody without a name gave can be saved.

## 0.3.0 - 2026-12-28

### Upgrade notes

- Add the second parameter, `Source`, where your code creates an `AmountFilled` or takes one apart.

### Changed

- `AmountFilled` has a second parameter, `Source`.

### Added

- An ability can react to an amount of its user that has run out or is full, with `on` of `emptied` or `filled` and the amount in `of`. The event `AmountEmptied` tells the first in code.
- The checks of each change also run the tests, and start the demo game, on Windows.
- `byBody` of a volume, `Volume.IsByBody` in code, counts whoever touches it with any part of their body as inside.
- `WaitsForPrice` of `AbilityOrder`, `BarOrder` and `UseAbility` lets an ability that repeats wait until its user can pay again, and `AbilityOptions.PriceWaitSeconds` says how often it looks.
- The causes `left` and `foundInside` of a trigger tell of each one who leaves a volume, and of each who is inside already when the trigger begins or is turned on. `reasons` says which ways out count.

### Fixed

- `BarOrder` and `ActionBars.Use` turn an ability that repeats to another target during its cooldown, as `AbilityOrder` and `Abilities.Use` do.
- `AbilityOrder` with `InPlace` and an item asks for sight from where the shot of that item leaves.

## 0.2.1 - 2026-12-28

### Added

- `WorldView.TryFindRoomOffDeck` finds room in the world for somebody whose platform is about to be gone.

### Fixed

- Whoever rides on a platform can be sent to a point on its deck, alone or in a formation, with nothing but its position. Of a party that a platform has parted, only those on the deck go there.
- `WorldView.TryFindRoom`, `PutBodies` and other questions about somebody who rides find the deck at a position on it.
- `WorldView.GetPlatformVelocity` tells the velocity also in the step in which the platform arrives.

## 0.2.0 - 2026-12-28

### Upgrade notes

- Build all navigation meshes again.
- Pass `INavigator.FindDeck` and `INavigator.MakeDeck` on in a navigator that wraps another one.
- Give no `NavigationRegion` a number from 2^63 on.

### Changed

- A file of a `NavigationMesh` from 0.1.0 is refused.
- People walk about on the deck of a platform while it is on the way. Only walks that lead elsewhere wait for the arrival.
- Followers who ride with their leader keep the formation on the deck. When a platform leaves or arrives, they stay where they stand until the leader walks on.
- `ore:keep-place` ends when a platform parts its owner from their leader, and when one leaves with both, unless both walk on on its deck.
- The goal of an `ore:move-to` on the deck of a platform goes along with it, also while the order waits for its turn.
- What has `things:blocks` and rides on a platform closes the ground of its deck on the way.
- Questions about the ground, such as `WorldView.CanWalkTo`, answer for the deck when they are about somebody who rides. The region of their place then stands for the deck.

### Added

- `RideBegan` and `RideEnded` tell that a platform carries a body.
- `KeptPlace` keeps a place that goes along with a platform, such as from `WorldView.TryKeepPlaceOf`.
- `WorldView.AreOnSameGround` tells whether a platform on the way keeps two apart.
- `WorldView.GetPlatformVelocity` tells how fast a platform carries somebody.
- An `ai:home` on the deck of a platform goes along when that carries its owner.
- `INavigator.FindDeck` and `INavigator.MakeDeck` give the ground of the deck of a `NavigationStop` by itself.
- `NavigationStop.PreparedObstacles` are the boxes for which the ground of its deck is prepared. `Levels.FindStops` gives those that stand on the platform in the level.

### Fixed

- Nobody walks across a hole or a notch in the deck of a platform at a stop.
- A volume with `things:blocks` that rides on a platform builds no ground of the level again on the way.

## 0.1.0 - 2026-12-28

The first version. The [README](README.md) lists what it can do.
