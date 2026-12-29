// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Ore.Content;
using Ore.Navigation;
using Ore.Physics.Shapes;
using Ore.Simulation.Actors;
using Ore.Simulation.Combat;
using Ore.Simulation.Facts;
using Ore.Simulation.Groups;
using Ore.Simulation.Items;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Projectiles;
using Ore.Simulation.Ragdolls;
using Ore.Simulation.State;
using Ore.Simulation.Volumes;

namespace Ore.Simulation.Rules;

/// <summary>Every rule a world can have, and every kind of state. It does not change, so several worlds can share
/// one.</summary>
public sealed class RuleSchema
{
    internal const string AttachName = "ore:attach";
    internal const string ChangeProjectileName = "ore:change-projectile";
    internal const string ChangeVolumeName = "ore:change-volume";
    internal const string ClaimName = "ore:claim";
    internal const string DeflectProjectileName = "ore:deflect-projectile";
    internal const string InterceptName = "ore:intercept";
    internal const string LeaveName = "ore:leave";
    internal const string MoveItemsName = "ore:move-items";
    internal const string MovePlatformName = "ore:move-platform";
    internal const string ChooseSetName = "ore:choose-set";
    internal const string ChargeItemName = "ore:charge-item";
    internal const string PourItemName = "ore:pour-item";
    internal const string PutBodiesName = "ore:put-bodies";
    internal const string ReturnName = "ore:return";
    internal const string SetFactName = "ore:set-fact";
    internal const string GiveNameName = "ore:give-name";
    internal const string RefusedName = "ore:refused";
    internal const string CreatedName = "ore:created";
    internal const string ChangeAmountName = "ore:change-amount";
    internal const string RegainName = "ore:regain";
    internal const string SetLeaderName = "ore:set-leader";

    private readonly Dictionary<Type, RuleDeclaration> _rules;
    private readonly Lazy<HashSet<Type>> _answeredKinds;

    internal RuleSchema(
        StateSchemaBuilder states,
        IReadOnlyDictionary<string, RuleDeclaration> rules,
        IReadOnlyDictionary<string, Operation> operations,
        IReadOnlyList<Amount> amounts,
        ClaimKind[] claims,
        BodyMovement? movement,
        VolumeOptions? volumes,
        GroupOptions? groups,
        ProjectileOptions? projectiles,
        ItemOptions? items,
        SlotNames slotNames,
        Equipment? equipment,
        FactNames? facts)
    {
        FactNames = facts;
        ItemOptions = items;
        SlotNames = slotNames;
        Equipment = equipment;
        ProjectileOptions = projectiles;
        GroupOptions = groups;
        VolumeOptions = volumes;
        Movement = movement;
        Amounts = amounts;
        Claims = claims;
        HoldingClaims = [.. claims.Where(kind => kind.Options.HoldsTarget)];
        PlacesAround = [.. claims.OfType<ClaimKind<PlaceAround>>()];
        Claim = (ClaimOperation)operations[ClaimName];
        Life = amounts.OfType<Life>().SingleOrDefault();
        Attach = (AttachOperation)operations[AttachName];
        Leave = (LeaveOperation)operations[LeaveName];
        Return = (ReturnOperation)operations[ReturnName];
        _rules = rules.Values.ToDictionary(rule => rule.ParametersType);
        Declarations = [.. rules.Values];
        _answeredKinds = new(() => RuleKinds.FindAnswered(Declarations.Select(static declaration => declaration.Rule)));
        for (int index = 0; index < Declarations.Count; index++)
        {
            Declarations[index].Index = index;
        }
        JsonSerializerOptions options = new()
        {
            Converters = { new AttachedRuleJsonConverter(rules) },
            TypeInfoResolver = new DefaultJsonTypeInfoResolver(),
        };
        World = states.AddState("ore:world", 1, RuleForms.Default.WorldState);
        Rule = states.AddStateUnchecked("ore:rule", 1, (JsonTypeInfo<AttachedRule>)options.GetTypeInfo(typeof(AttachedRule)));
        Owner = states.AddLink("ore:owner", TargetRemoval.RemoveSource);
        EndsWith = states.AddLink("ore:ends-with", TargetRemoval.ClearLink);
        Ended = states.AddFlag("ore:ended");
        Timers = states.AddList("ore:timers", 1, RuleForms.Default.RuleTimer, dueTick: timer => timer.DueTick);
        Duration = states.AddState("ore:duration", 1, RuleForms.Default.RuleDuration, dueTick: duration => duration.DueTick);
        Source = states.AddState("ore:source", 1, RuleForms.Default.WeakId);
        Ability = states.AddState("ore:ability", 1, RuleForms.Default.DefinitionId);
        AttachedBy = states.AddState("ore:attached-by", 1, RuleForms.Default.WeakId);
        StartedBy = states.AddLink("ore:started-by", TargetRemoval.ClearLink);
        FreeOf = states.AddList("ore:free-of", 1, RuleForms.Default.WeakId);
        MissedEnds = states.AddList("ore:missed-ends", 1, RuleForms.Default.MissedEnd);
        BondOf = states.AddLink("ore:bond-of", TargetRemoval.RemoveSource);
        BoundTo = states.AddLink("ore:bound-to", TargetRemoval.ClearLink);
        WhileInside = states.AddLink("ore:while-inside", TargetRemoval.ClearLink);
        Beside = states.AddLink("ore:beside", TargetRemoval.ClearLink);
        Lifetime = states.AddState("ore:lifetime", 1, RuleForms.Default.Lifetime);
        Lasting = states.AddFlag("ore:lasting");
        Asleep = states.AddState("ore:asleep", 1, RuleForms.Default.SleepReasons);
        NeverAwake = states.AddFlag("ore:never-awake");
        Step = states.AddFlag("ore:step");
        Idle = states.AddFlag("ore:idle");
        GivenBy = states.AddState("ore:given-by", 1, RuleForms.Default.DefinitionId);
        WhileAwake = states.AddFlag("ore:while-awake");
        Away = states.AddFlag("ore:away");
        StaysInVolumes = states.AddFlag("ore:stays-in-volumes");
        KeepsBonds = states.AddFlag("ore:keeps-bonds");
        WatchOf = states.AddLink("ore:watch-of", TargetRemoval.RemoveSource);
        Watched = states.AddLink("ore:watched", TargetRemoval.RemoveSource);
        Order = states.AddState("ore:order", 1, RuleForms.Default.Int64);
        ClaimOf = states.AddLink("ore:claim-of", TargetRemoval.RemoveSource);
        Priority = states.AddState("ore:priority", 1, RuleForms.Default.Int32);
        LostClaim = states.AddState("ore:lost-claim", 1, RuleForms.Default.LostClaim);
        Strength = states.AddState("ore:strength", 1, RuleForms.Default.Double);
        Body = states.AddState("ore:body", 1, RuleForms.Default.CylinderShape);
        Hitbox = states.AddState("ore:hitbox", 1, RuleForms.Default.Hitbox);
        BoundingRadius = states.AddState("ore:bounding-radius", 1, RuleForms.Default.Single);
        Place = states.AddState("ore:place", 1, RuleForms.Default.NavigationPlace);
        Facing = states.AddState("ore:facing", 1, RuleForms.Default.Single);
        Velocity = states.AddState("ore:velocity", 1, RuleForms.Default.Vector3);
        PushSeconds = states.AddState("ore:push-seconds", 1, RuleForms.Default.Single);
        BesideGround = states.AddFlag("ore:beside-ground");
        PutBodies = new PutBodiesOperation(Place, Facing);
        Volume = states.AddState("ore:volume", 2, RuleForms.Default.VolumeState);
        VolumeOff = states.AddFlag("ore:volume-off", isLasting: true);
        CarriedBy = states.AddLink("ore:carried-by", TargetRemoval.RemoveSource);
        Inside = states.AddList("ore:inside", 1, RuleForms.Default.WeakId);
        EnteredAsleep = states.AddList("ore:entered-asleep", 1, RuleForms.Default.WeakId);
        ChangeVolume = new ChangeVolumeOperation(Volume, VolumeOff);
        Platform = states.AddFlag("ore:platform", isLasting: true);
        OnTheWay = states.AddFlag("ore:on-the-way");
        RidesOn = states.AddLink("ore:rides-on", TargetRemoval.ClearLink);
        PlaceOnDeck = states.AddState("ore:place-on-deck", 1, RuleForms.Default.PlaceOnDeck);
        PlatformStep = states.AddState("ore:platform-step", 1, RuleForms.Default.PlatformStep);
        VelocityAtArrival = states.AddState("ore:velocity-at-arrival", 1, RuleForms.Default.Vector3);
        DeckOfPlatform = states.AddState("ore:deck-of-platform", 1, RuleForms.Default.DeckOfPlatform);
        BoxOnDeck = states.AddState("ore:box-on-deck", 1, RuleForms.Default.NavigationObstacle);
        KeptGoals = states.AddList("ore:kept-goals", 1, RuleForms.Default.KeptPlace);
        MovePlatform = new MovePlatformOperation(Volume, OnTheWay);
        Projectile = states.AddState("ore:projectile", 2, RuleForms.Default.ProjectileState);
        Struck = states.AddList("ore:struck", 1, RuleForms.Default.StruckBody);
        ChangeProjectile = new ChangeProjectileOperation(Projectile, Struck);
        DeflectProjectile = new DeflectProjectileOperation(Projectile, Struck);
        Group = states.AddFlag("ore:group");
        SetLeaderLink = states.AddLink("ore:set-leader", TargetRemoval.ClearLink);
        Leader = states.AddLink("ore:leader", TargetRemoval.ClearLink);
        SetLeader = new SetLeaderOperation(SetLeaderLink);
        Holder = states.AddLink("ore:holder", TargetRemoval.RemoveSource, refuseLoops: true);
        Slots = states.AddState("ore:slots", 2, slotNames.SavedForm);
        Ground = states.AddState("ore:ground", 1, RuleForms.Default.NavigationPlace);
        Cell = states.AddState("ore:cell", 1, RuleForms.Default.GridCell);
        ChosenSet = states.AddState("ore:chosen-set", 1, RuleForms.Default.Int32, isLasting: true);
        ChooseSet = new ChooseSetOperation(ChosenSet);
        Pile = states.AddState("ore:pile", 1, RuleForms.Default.Double, isLasting: true);
        MoveItems = new MoveItemsOperation(items, Holder, Slots, Ground, Facing, Cell, Pile);
        ChargeItem = new ChargeItemOperation(Pile);
        PourItem = new PourItemOperation(Pile);
        Name = states.AddState("ore:name", 1, RuleForms.Default.DefinitionId);
        GivenNames = states.AddList("ore:given-names", 1, RuleForms.Default.DefinitionId, isLasting: true);
        GiveName = new GiveNameOperation(Name);
        Facts = states.AddList("ore:facts", 1, RuleForms.Default.FactEntry, isLasting: true);
        SetFact = new SetFactOperation();
        Dictionary<string, Operation> all = new(operations)
        {
            [PutBodiesName] = PutBodies,
            [ChangeVolumeName] = ChangeVolume,
            [MovePlatformName] = MovePlatform,
            [ChangeProjectileName] = ChangeProjectile,
            [DeflectProjectileName] = DeflectProjectile,
            [InterceptName] = Intercept,
            [SetLeaderName] = SetLeader,
            [SetFactName] = SetFact,
            [GiveNameName] = GiveName,
            [RefusedName] = Refused,
            [CreatedName] = Created,
            [ChangeAmountName] = ChangeAmount,
            [RegainName] = Regain,
            [MoveItemsName] = MoveItems,
            [ChooseSetName] = ChooseSet,
            [ChargeItemName] = ChargeItem,
            [PourItemName] = PourItem,
        };
        Operations = all;
        States = states.Build();
        FactResets = facts is { AnyResetsOnLoad: true } ? new(Facts, facts, States) : null;
        LinkKind[] ownLinks = [Owner, BondOf, WatchOf, Watched, ClaimOf, .. claims.Select(kind => kind.Target)];
        HoldingLinks = [.. States.Kinds.ToArray().OfType<LinkKind>()
            .Where(kind => kind.OnTargetRemoved == TargetRemoval.RemoveSource && !ownLinks.Contains(kind))];
    }

    internal StateSchema States { get; }

    internal IReadOnlyDictionary<string, Operation> Operations { get; }

    /// <summary>Every rule, in the order of <see cref="RuleDeclaration.Index"/>.</summary>
    internal IReadOnlyList<RuleDeclaration> Declarations { get; }

    /// <summary>The kinds of call that any rule answers. Found for the first world, since what a rule hears can depend on what the game has set up by then.</summary>
    internal HashSet<Type> AnsweredKinds => _answeredKinds.Value;

    internal IReadOnlyList<Amount> Amounts { get; }

    /// <summary>The kinds of claims, each at its index.</summary>
    internal ClaimKind[] Claims { get; }

    internal ClaimKind[] HoldingClaims { get; }

    internal ClaimKind<PlaceAround>[] PlacesAround { get; }

    internal ClaimOperation Claim { get; }

    internal AttachOperation Attach { get; }

    internal LeaveOperation Leave { get; }

    internal ReturnOperation Return { get; }

    internal PutBodiesOperation PutBodies { get; }

    /// <summary>The space that an entity takes up where it stands.</summary>
    internal StateKind<CylinderShape> Body { get; }

    /// <summary>The space in which shots and areas reach it, for those for whom it is another than the body.</summary>
    internal StateKind<Hitbox> Hitbox { get; }

    /// <summary>How far from its middle areas reach it, for those for whom that is given.</summary>
    internal StateKind<float> BoundingRadius { get; }

    /// <summary>Where a body stands. Only the engine changes it, together with the index of the bodies.</summary>
    internal StateKind<NavigationPlace> Place { get; }

    /// <summary>How a body faces where it stands, as in <see cref="Turning"/>. Every body with a place has it.</summary>
    internal StateKind<float> Facing { get; }

    /// <summary>How a body moved in the last step, in metres per second, if it walked. Others avoid it by this.</summary>
    internal StateKind<Vector3> Velocity { get; }

    /// <summary>How long a body that stands can still be pushed aside, since it or somebody who pushes it has come there.</summary>
    internal StateKind<float> PushSeconds { get; }

    /// <summary>Of a body whose ground has closed below it, until it has come onto the nearest.</summary>
    internal FlagKind BesideGround { get; }

    /// <summary>How bodies move, or null for a game in which none moves by itself.</summary>
    internal BodyMovement? Movement { get; }

    /// <summary>Held on a target by those who stand between two others around it, or null without orders.</summary>
    internal ClaimKind? OverlapsAround { get; init; }

    /// <summary>What those remember who approach somebody, or null without orders.</summary>
    internal StateKind<ApproachState>? Approaching { get; init; }

    /// <summary>The claim on whoever plays a clip by <see cref="Orders.Animate"/>, or null if no such order is declared.</summary>
    internal ConditionKind? Animated { get; init; }

    internal int MostSteps { get; init; } = OrderOptions.UsualMostSteps;

    internal FailedStep WhenAStepFails { get; init; }

    internal TurnOptions Turns { get; init; } = new();

    /// <summary>The claim of <see cref="RuleSchemaBuilder.AddUntargetable"/>, or null if no rule needs it.</summary>
    internal ConditionKind? Untargetable { get; init; }

    /// <summary>The claim of <see cref="Groups.Controlled"/>, or null if the game does not declare it.</summary>
    internal ConditionKind? Controlled { get; init; }

    /// <summary>The claim of <see cref="RuleSchemaBuilder.AddTimeScale"/>, or null if no rule needs it.</summary>
    internal ClaimKind<float>? TimeScale { get; init; }

    internal StateKind<VolumeState> Volume { get; }

    /// <summary>Of a volume in which nobody is inside for now.</summary>
    internal FlagKind VolumeOff { get; }

    /// <summary>From a volume to whoever carries it.</summary>
    internal LinkKind CarriedBy { get; }

    /// <summary>The volumes that a body is in.</summary>
    internal ListKind<WeakId> Inside { get; }

    /// <summary>Of a body or a volume that is away: the others with which it entered or was entered since, so that its rules have not heard of it.</summary>
    internal ListKind<WeakId> EnteredAsleep { get; }

    internal ChangeVolumeOperation ChangeVolume { get; }

    /// <summary>A volume that is a platform in the middle of a ride.</summary>
    internal FlagKind OnTheWay { get; }

    /// <summary>Of a volume that carries whoever is on it, from its rule or its first <see cref="MovePlatform"/> on.</summary>
    internal FlagKind Platform { get; }

    /// <summary>From whatever rides to the platform.</summary>
    internal LinkKind RidesOn { get; }

    internal StateKind<PlaceOnDeck> PlaceOnDeck { get; }

    /// <summary>Of a platform that is on the way.</summary>
    internal StateKind<PlatformStep> PlatformStep { get; }

    /// <summary>Of whoever a platform has carried to its stop in the last step, how fast it was. The next step takes it away.</summary>
    internal StateKind<Vector3> VelocityAtArrival { get; }

    /// <summary>Of a platform that has stood at a stop with ground on its deck.</summary>
    internal StateKind<DeckOfPlatform> DeckOfPlatform { get; }

    /// <summary>Of a rider that closes the ground of the deck, the box that it closes in the frame of that ground. Worked out anew in each step it would be another one by a rounding.</summary>
    internal StateKind<NavigationObstacle> BoxOnDeck { get; }

    /// <summary>Of a <see cref="Walk"/> or an <see cref="Orders.MoveTo"/> with a goal on a platform, all of its goals. They count in place of those that it was given.</summary>
    internal ListKind<KeptPlace> KeptGoals { get; }

    internal MovePlatformOperation MovePlatform { get; }

    /// <summary>How volumes work, or null for a game without them.</summary>
    internal VolumeOptions? VolumeOptions { get; }

    internal StateKind<ProjectileState> Projectile { get; }

    /// <summary>The bodies that a projectile has struck.</summary>
    internal ListKind<StruckBody> Struck { get; }

    internal ChangeProjectileOperation ChangeProjectile { get; }

    internal DeflectProjectileOperation DeflectProjectile { get; }

    internal InterceptOperation Intercept { get; } = new();

    /// <summary>How projectiles work, or null for a game without them.</summary>
    internal ProjectileOptions? ProjectileOptions { get; }

    /// <summary>Marks a group.</summary>
    internal FlagKind Group { get; }

    /// <summary>From a group to the member that was named to lead it.</summary>
    internal LinkKind SetLeaderLink { get; }

    /// <summary>From a group to the member that leads it now.</summary>
    internal LinkKind Leader { get; }

    internal SetLeaderOperation SetLeader { get; }

    /// <summary>What groups do, or null for a game without them.</summary>
    internal GroupOptions? GroupOptions { get; }

    /// <summary>From an item to whoever holds it.</summary>
    internal LinkKind Holder { get; }

    /// <summary>The slots in which an item is worn, as in <see cref="Characters.Equipment.SlotSet.Bits"/>. Every item has it.</summary>
    internal StateKind<ulong> Slots { get; }

    /// <summary>Where an item lies that nobody holds.</summary>
    internal StateKind<NavigationPlace> Ground { get; }

    /// <summary>Where a carried item lies in the grid of its holder, if that has one.</summary>
    internal StateKind<GridCell> Cell { get; }

    /// <summary>What is left in a pile, for an item that stands for more than one.</summary>
    internal StateKind<double> Pile { get; }

    /// <summary>The set of weapons that somebody uses, for whoever has chosen one.</summary>
    internal StateKind<int> ChosenSet { get; }

    internal MoveItemsOperation MoveItems { get; }

    internal ChooseSetOperation ChooseSet { get; }

    internal ChargeItemOperation ChargeItem { get; }

    internal PourItemOperation PourItem { get; }

    /// <summary>How items work, or null for a game without them.</summary>
    internal ItemOptions? ItemOptions { get; }

    internal SlotNames SlotNames { get; }

    internal Equipment? Equipment { get; }

    /// <summary>Whether a layout says where somebody can wear things. Otherwise everybody has all slots.</summary>
    internal bool HasLayouts => Equipment is not null || ItemOptions?.LayoutOf is not null;

    internal SlotLayout? FindLayout(WorldView world, EntityId wearer) =>
        (Equipment is { } equipment ? equipment.LayoutOf(world, wearer) : ItemOptions?.LayoutOf?.Invoke(world, wearer)) is { } layout ? SlotNames.Get(layout) : null;

    /// <summary>The name by which content speaks of an entity.</summary>
    internal StateKind<DefinitionId> Name { get; }

    /// <summary>All names that <see cref="Rules.GiveName"/> gave, which the world keeps for good.</summary>
    internal ListKind<DefinitionId> GivenNames { get; }

    internal GiveNameOperation GiveName { get; }

    /// <summary>The facts of an entity that do not have their default.</summary>
    internal ListKind<FactEntry> Facts { get; }

    internal SetFactOperation SetFact { get; }

    internal RefusedOperation Refused { get; } = new();

    internal CreatedOperation Created { get; } = new();

    internal ChangeAmountOperation ChangeAmount { get; } = new();

    internal RegainOperation Regain { get; } = new();

    /// <summary>The aspects whose changes are counted for screens.</summary>
    public ChangeAspects ChangeAspects { get; init; } = new();

    /// <summary>The facts there are, or null for a game without them.</summary>
    internal FactNames? FactNames { get; }

    /// <summary>Leaves out of a save what a load resets, or null if no fact is so.</summary>
    internal FactResets? FactResets { get; }

    /// <summary>What the parameters of rules refer to, if <see cref="Setup.GameSetup"/> has built this.</summary>
    internal ContentCatalog? Content { get; init; }

    /// <summary>What mechanisms add to a save of a world, in the order in which they were added.</summary>
    internal IReadOnlyList<SavePart> SaveParts { get; init; } = [];

    internal IReadOnlyList<Func<SaveScope, Refusal?>> SaveChecks { get; init; } = [];

    /// <summary>The life of actors, or null for a game without it.</summary>
    internal Life? Life { get; }

    /// <summary>The links of the game whose source goes with the target, such as from an item to the chest that holds it.
    /// </summary>
    internal LinkKind[] HoldingLinks { get; }

    /// <summary>The state of the one entity that stands for the world.</summary>
    internal StateKind<WorldState> World { get; }

    /// <summary>What an entity that is a use of a rule is a use of.</summary>
    internal StateKind<AttachedRule> Rule { get; }

    /// <summary>From a use of a rule to what it is attached to.</summary>
    internal LinkKind Owner { get; }

    /// <summary>From what a rule started to that use of the rule, when it ends with it.</summary>
    internal LinkKind EndsWith { get; }

    /// <summary>Marks what ended or was removed. It can still be read until the next step begins.</summary>
    internal FlagKind Ended { get; }

    internal ListKind<RuleTimer> Timers { get; }

    /// <summary>When a use of a rule ends. One that is endless has none.</summary>
    internal StateKind<RuleDuration> Duration { get; }

    /// <summary>Marks a use of a rule that lasts because whoever attached it said so.</summary>
    internal FlagKind Lasting { get; }

    /// <summary>How long a use of a rule lives at most.</summary>
    internal StateKind<Lifetime> Lifetime { get; }

    /// <summary>Why a use of a rule sleeps. One that is awake has none.</summary>
    internal StateKind<SleepReasons> Asleep { get; }

    /// <summary>Marks an item that needs something which its wearer lacks, and a rule of a skill of which its owner has no rank.</summary>
    internal FlagKind Idle { get; }

    /// <summary>The skill that gives a rule.</summary>
    internal StateKind<DefinitionId> GivenBy { get; }

    internal IItemNeeds? ItemNeeds { get; init; }

    /// <summary>The amount that an item becomes for whoever gets it, or null.</summary>
    internal Func<WorldView, EntityId, Amount?>? FindAmountOfItem { get; init; }

    /// <summary>Whether an item goes by the id or the mark that somebody asks for.</summary>
    internal Func<WorldView, EntityId, DefinitionId, bool>? GoesBy { get; init; }

    /// <summary>Whether an ability has one of some marks.</summary>
    internal Func<DefinitionId, IReadOnlyList<DefinitionId>, bool>? AbilityHasAnyMark { get; init; }

    /// <summary>Whether somebody has an item in a hand, so that it can decide about their stance.</summary>
    internal Func<WorldView, EntityId, EntityId, bool>? IsInHand { get; init; }

    /// <summary>How many like an item a pile can have.</summary>
    internal Func<WorldView, EntityId, int>? FindMostInPile { get; init; }

    /// <summary>How much an item holds when it is full, or 1 for each without it.</summary>
    internal Func<WorldView, EntityId, double?>? FindCapacity { get; init; }

    internal Func<WorldView, EntityId, ItemUse?>? FindUse { get; init; }

    internal RagdollFalls? Falls { get; init; }

    internal IMovingHitboxes? MovingHitboxes { get; init; }

    /// <summary>The rules that somebody who has died gets then, by who died and who did it.</summary>
    internal Func<WorldView, EntityId, EntityId, IReadOnlyList<RuleParameters>>? FindRulesOfDeath { get; init; }

    internal IRuleGivers? RuleGivers { get; init; }

    internal IItemSets? ItemSets { get; init; }

    /// <summary>Marks a use of a rule that was attached asleep and did not wake yet.</summary>
    internal FlagKind NeverAwake { get; }

    /// <summary>Marks what a rule started and ends when that rule falls asleep.</summary>
    internal FlagKind WhileAwake { get; }

    /// <summary>Marks what is not in the active world.</summary>
    internal FlagKind Away { get; }

    /// <summary>Who is away and stays in the volumes, or as a volume keeps those who do.</summary>
    internal FlagKind StaysInVolumes { get; }

    /// <summary>Who is away and is sure to come back.</summary>
    internal FlagKind KeepsBonds { get; }

    /// <summary>From a watch to the use of a rule that watches.</summary>
    internal LinkKind WatchOf { get; }

    /// <summary>From a watch to what is watched.</summary>
    internal LinkKind Watched { get; }

    /// <summary>From a claim to the use of a rule that holds it.</summary>
    internal LinkKind ClaimOf { get; }

    internal StateKind<int> Priority { get; }

    /// <summary>In place of the target of a claim that was lost, until its rule hears of it.</summary>
    internal StateKind<LostClaim> LostClaim { get; }

    /// <summary>How strong a use of a rule is in its stack. One that does not compete has none.</summary>
    internal StateKind<double> Strength { get; }

    /// <summary>The number of a watch, a claim, an order or an action, lower for one that began earlier.</summary>
    internal StateKind<long> Order { get; }

    /// <summary>Who attached a use of a rule. If nobody did, it has none.</summary>
    internal StateKind<WeakId> Source { get; }

    /// <summary>From a use of a rule to the one that attached it, or whose entity was created with it.</summary>
    internal StateKind<WeakId> AttachedBy { get; }

    /// <summary>The ability that has attached a rule. One that no ability has attached has none.</summary>
    internal StateKind<DefinitionId> Ability { get; }

    /// <summary>From a use of a rule to the one that attached it, or if that has ended, to whoever attached that one.</summary>
    internal LinkKind StartedBy { get; }

    /// <summary>The rules whose holds leave a use of a rule alone because of one that has ended and started it.</summary>
    internal ListKind<WeakId> FreeOf { get; }

    /// <summary>Which of those that it attached ended while a use of a rule slept.</summary>
    internal ListKind<MissedEnd> MissedEnds { get; }

    /// <summary>From a bond to the use of a rule that is bound.</summary>
    internal LinkKind BondOf { get; }

    /// <summary>From a bond to what the rule ends with.</summary>
    internal LinkKind BoundTo { get; }

    /// <summary>From a rule to the volume that its owner has to be in.</summary>
    internal LinkKind WhileInside { get; }

    /// <summary>From an order to the one of the same line that it goes on beside, as <see cref="Rule{TParameters}.LeavesRoomFor"/> says.</summary>
    internal LinkKind Beside { get; }

    /// <summary>Whether it was placed as a step behind others.</summary>
    internal FlagKind Step { get; }

    /// <exception cref="ArgumentException">No rule has such parameters.</exception>
    internal RuleDeclaration RuleOf(RuleParameters parameters)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        return _rules.TryGetValue(parameters.GetType(), out RuleDeclaration? rule)
            ? rule
            : throw new ArgumentException($"No rule has the parameters {parameters.GetType().Name}.", nameof(parameters));
    }
}
