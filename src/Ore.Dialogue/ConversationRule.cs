// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation;
using Ore.Simulation.Actors;
using Ore.Simulation.Combat;
using Ore.Simulation.Commands;
using Ore.Simulation.Facts;
using Ore.Simulation.Groups;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;
using Ore.Simulation.Triggers;

namespace Ore.Dialogue;

internal enum ConversationTimer
{
    Turned,
    LineOver,
    Look,
    Gathered,
    Stopped,
    Report,
}

[NoAllocation]
internal sealed partial class ConversationRule(
    ConversationOptions options, GameSetup setup, Conversations conversations, CountOperation count, TellOperation<PauseChanged> tell, TellOperation<TalkEnded> tellEnded)
    : Rule<Conversation, ConversationState>, IReactTo<Attached>, IReactTo<Ended>, IReactTo<Awoke>, IReactTo<ReachChanged>, IReactTo<StartedRuleEnded>, IReactTo<StartedRuleDone>,
        IReactTo<Faced>, IReactToWatched<Faced>, IReactTo<GoOn>, IReactTo<Attacked>, IReactToWatched<Attacked>, IReactTo<Harmed>,
        IReactToWatched<Harmed>, IReactToWatched<MemberJoined>, IReactTo<WalkBegan>, IReactToWatched<WalkBegan>, IReactToTimer<ConversationTimer>, ICommandGiver, IPreviewStep<Conversation>
{
    private static readonly Refusal DoesThat = new("they do that already") { Kind = new("ore:same-as-present") };
    private static readonly Refusal BrokenOff = new("it was broken off") { Kind = new("dialogue:broken-off") };
    private static readonly Refusal NoWayToBeSeen = new("no way leads to where they can be seen") { Kind = new("dialogue:no-way") };

    private static readonly Refusal NothingToSay = new("they have nothing to say") { Kind = new("dialogue:nothing-to-say") };
    private static readonly Refusal Attacked = new("somebody was attacked") { Kind = new("dialogue:attacked") };

    private static readonly DefinitionId NoWay = new("ore:no-way");

    private const float LookSeconds = 0.25f;

    // In metres. If the speaker comes to stand farther from where they were expected, the party is sent there.
    private const float FarFromExpected = 2;

    private readonly ConversationOptions _options = options;
    private readonly FactNames _names = setup.Facts;
    private readonly GameCommands _commands = setup.Commands;
    private readonly ContentCatalog _content = setup.Content;
    private readonly Conversations _conversations = conversations;
    private readonly CountOperation _count = count;
    private readonly TellOperation<PauseChanged> _tell = tell;
    private readonly TellOperation<TalkEnded> _tellEnded = tellEnded;

    protected override StackId? GetStack(Conversation parameters) => _options.Orders.Line;

    protected override bool EndsWhenItThrows => true;

    protected override Lifetime? GetLifetime(Conversation parameters) => Lifetime.UntilDown;

    // A second click does not begin the talk anew.
    protected override StackAnswer Meet(PresentRule present, in ArrivingRule<Conversation> arriving) =>
        present.AttachedBy == arriving.AttachedBy && arriving.Parameters.Equals(present.Parameters)
            ? StackAnswer.KeepPresent(DoesThat)
            : StackAnswer.KeepBoth;

    // Whoever walks up to somebody plays no clip on the way, and whoever sits or works without an end stops that to talk.
    protected override bool LeavesRoomFor(Conversation parameters, EntityId use, RuleParameters other, EntityId giver, WorldView world) =>
        use == default
            ? parameters.WalkSpeed is null && Conversations.IsClipWithEnd(other)
            : (other is Animate || Conversations.IsBesideTalk(world, use, other, giver)) && (parameters.WalkSpeed is null || (world.TryGetState(use, out ConversationState state) && state.Step >= ConversationStep.Gathers));

    protected override Refusal? Check(Conversation parameters, EntityId owner, WorldView world) =>
        owner == parameters.Listener ? Alone()
            : IsGone(world, parameters.Listener) ? Refusal.Gone
            : _options.Refuse?.Invoke(world, owner, parameters.Listener) is { } why ? why
            : FindNode(parameters, owner, world) is null ? NothingToSay
            : null;

    protected override Refusal? CheckAhead(Conversation parameters, EntityId owner, WorldView world) =>
        owner == parameters.Listener ? Alone() : IsGone(world, parameters.Listener) ? Refusal.Gone : null;

    private static bool IsGone(WorldView world, EntityId who) => !world.Exists(who) || world.IsAway(who);

    // Made when somebody is to talk to themselves.
    [IgnoreAllocation]
    private static Refusal Alone() => new("nobody talks to themselves") { IsMistake = true };

    public void React(RuleContext rule, in Attached happened)
    {
        SetState(rule, new ConversationState { Start = "", Node = "", Log = "" });
        if (Parameters(rule).WalkSpeed is null)
        {
            Gather(rule);
        }
        else
        {
            CallParty(rule);
            WalkUp(rule, needsSight: true);
        }
    }

    public void React(RuleContext rule, in Ended happened)
    {
        if (State(rule).Step == ConversationStep.Talks)
        {
            LetGo(rule);
            rule.Request(_tellEnded, new TalkEnded(rule.World.Entity, rule.Owner, Parameters(rule).Listener));
        }
    }

    // What the talk has started ends only after this call has landed, and whoever hears that it is over may send its people away. Once for each talk.
    [IgnoreAllocation]
    private static void LetGo(RuleContext rule)
    {
        List<EntityId> started = [];
        rule.World.FindRulesAttachedBy(rule.Id, started);
        foreach (EntityId one in started)
        {
            if (rule.World.GetParameters(one) is TakesPart)
            {
                rule.End(one);
            }
        }
    }

    // After a stun the walk is still there. After another order it is gone. The party is free since the talk fell asleep.
    public void React(RuleContext rule, in Awoke happened)
    {
        if (State(rule).Step < ConversationStep.Gathers && IsGone(rule.World, Parameters(rule).Listener))
        {
            rule.Fail(Refusal.Gone);
            return;
        }
        if (State(rule) is { GathersParty: true, Step: ConversationStep.Walks })
        {
            SendParty(rule, WhereToStand(rule), FindParty(rule));
        }
        else if (State(rule).Step == ConversationStep.Waits)
        {
            SendParty(rule, rule.World.GetPlaceOnGround(rule.Owner), FindParty(rule));
            WaitForParty(rule);
        }
        if (State(rule).Step == ConversationStep.Walks && !rule.World.TryResolve(State(rule).Approach, out _))
        {
            WalkUp(rule, State(rule).NeedsSight);
        }
    }

    public void React(RuleContext rule, in ReachChanged happened)
    {
        if (happened.IsInReach && State(rule).Step == ConversationStep.Walks && new WeakId(happened.Approach) == State(rule).Approach)
        {
            rule.End(happened.Approach);
            if (!State(rule).NeedsSight && !rule.World.CanReach(rule.Owner, happened.Target))
            {
                rule.Fail(NoWayToBeSeen);
            }
            else if (State(rule).GathersParty)
            {
                HoldListener(rule);
            }
            else
            {
                Gather(rule);
            }
        }
    }

    public void React(RuleContext rule, in StartedRuleEnded happened)
    {
        ConversationState state = State(rule);
        WeakId ended = new(happened.Rule);
        if (ended == state.Command)
        {
            if (happened.Reason == EndReason.Finished)
            {
                Continue(rule, ScriptPlace.WentOn);
            }
            else
            {
                FailCommand(rule, happened.Why ?? BrokenOff);
            }
        }
        else if (ended == state.Approach)
        {
            if (state.Step == ConversationStep.Walks && happened.Why is null)
            {
                // A talk that slept walks on as it wakes, which it hears only after this.
                rule.StartTimer(ConversationTimer.Stopped, 0);
            }
            else if (state.Step == ConversationStep.Walks && happened.Why is { } why)
            {
                // Nobody gets close to somebody on a plinth, but near enough to talk.
                if (state.NeedsSight && why.Kind == NoWay)
                {
                    WalkUp(rule, needsSight: false);
                }
                else
                {
                    rule.Fail(why);
                }
            }
        }
        else if (state.Step < ConversationStep.Gathers)
        {
            // The others are the orders of the party.
            if (ended == state.Held)
            {
                rule.Fail(happened.Why ?? Refusal.Gone);
            }
        }
        else if (happened.Reason == EndReason.Replaced)
        {
            // Something else turns them now, so the talk need not wait for it.
            NoteFaced(rule, happened.Rule);
        }
        else if (ended != state.SpeakerTurns && ended != state.ListenerTurns && !(happened.Reason == EndReason.Cancelled && rule.World.GetParameters(happened.Rule) is Face))
        {
            rule.Fail(happened.Why ?? Refusal.Gone);
        }
    }

    public void React(RuleContext rule, in StartedRuleDone happened)
    {
        if (State(rule).Command == new WeakId(happened.Rule))
        {
            Continue(rule, ScriptPlace.WentOn);
        }
    }

    public void React(RuleContext rule, in Faced happened) => NoteFaced(rule, happened.Face);

    public void ReactToWatched(RuleContext rule, EntityId watched, in Faced happened) => NoteFaced(rule, happened.Face);

    public void React(RuleContext rule, in WalkBegan happened) => NoteWalk(rule, happened);

    public void ReactToWatched(RuleContext rule, EntityId watched, in WalkBegan happened) => NoteWalk(rule, happened);

    public void React(RuleContext rule, in Attacked happened) => NoteAttack(rule, happened.Outcome);

    public void ReactToWatched(RuleContext rule, EntityId watched, in Attacked happened) => NoteAttack(rule, happened.Outcome);

    public void React(RuleContext rule, in Harmed happened) => NoteHarm(rule, happened.Outcome);

    public void ReactToWatched(RuleContext rule, EntityId watched, in Harmed happened) => NoteHarm(rule, happened.Outcome);

    public void ReactToWatched(RuleContext rule, EntityId watched, in MemberJoined happened) => rule.Watch(happened.Who);

    public void React(RuleContext rule, in GoOn happened)
    {
        if (happened.Talk == rule.Id && happened.Pause == State(rule).Pause)
        {
            Continue(rule, happened.Answer is { } answer ? answer.ToString(System.Globalization.CultureInfo.InvariantCulture) : ScriptPlace.WentOn);
        }
    }

    public void ReactToTimer(RuleContext rule, ConversationTimer timer, int times)
    {
        if (timer == ConversationTimer.LineOver)
        {
            Continue(rule, ScriptPlace.WentOn);
        }
        else if (timer == ConversationTimer.Turned && State(rule).Step == ConversationStep.Turns)
        {
            Begin(rule);
        }
        else if (timer == ConversationTimer.Look && !Gathering.IsAnybodyOnTheWay(rule, _options.Orders))
        {
            // The talk gathers its people in the next step, when it has heard that these orders have ended.
            rule.StopTimer(ConversationTimer.Look);
            Gathering.Release(rule);
            rule.StartTimer(ConversationTimer.Gathered, 0);
        }
        else if (timer == ConversationTimer.Gathered)
        {
            Gather(rule);
        }
        else if (timer == ConversationTimer.Stopped && State(rule).Step == ConversationStep.Walks && !rule.World.TryResolve(State(rule).Approach, out _))
        {
            rule.Fail(BrokenOff);
        }
        else if (timer == ConversationTimer.Report)
        {
            WaitsLong(rule);
        }
    }

    // Made once for a command that takes long.
    [IgnoreAllocation]
    private void WaitsLong(RuleContext rule)
    {
        if (_conversations.TryGetView(rule.World, rule.Id, out ConversationView? view) && view!.Waits is CommandPause command
            && _commands.TryRead(command.Name, command.Arguments, out PreparedCommand? prepared, out _))
        {
            rule.Warn($"The talk at '{State(rule).Node}', '{command.Name}' ({string.Join(", ", prepared.Names)}): it has waited {_options.ReportsWaitAfter} s, and has no limit.");
        }
    }

    private string? FindNode(Conversation parameters, EntityId owner, WorldView world) =>
        parameters.Node ?? _options.FindNode(world, owner, parameters.Listener);

    // How long a talk lasts is up to the player.
    [IgnoreAllocation]
    public StepOutline Preview(EntityId order, Conversation parameters, EntityId owner, WorldView world) =>
        new() { Target = parameters.Listener, Walk = parameters.WalkSpeed is null ? null : ApproachOf(parameters, needsSight: true).FindWalk(world) };

    // Whoever has no body cannot turn, and the timer lets the talk begin.
    [IgnoreAllocation]
    private static WeakId Turn(RuleContext rule, EntityId body, EntityId to)
    {
        rule.Attach(new Attach(body, new Face(to)) { Lasts = Lasts.WithRule }, out EntityId face).MayBeRefused();
        return new WeakId(face);
    }

    private void NoteFaced(RuleContext rule, EntityId face)
    {
        ConversationState state = State(rule);
        if (state.Step != ConversationStep.Turns)
        {
            return;
        }
        WeakId faced = new(face);
        state = state with
        {
            SpeakerTurns = state.SpeakerTurns == faced ? null : state.SpeakerTurns,
            ListenerTurns = state.ListenerTurns == faced ? null : state.ListenerTurns,
        };
        SetState(rule, state);
        if (state.SpeakerTurns is null && state.ListenerTurns is null)
        {
            rule.StopTimer(ConversationTimer.Turned);
            Begin(rule);
        }
    }

    // Once for each walk. The talk would turn them back as they arrive, and the last order counts.
    [IgnoreAllocation]
    private void NoteWalk(RuleContext rule, in WalkBegan happened)
    {
        WorldView world = rule.World;
        EntityId order = world.GetAttachedBy(happened.Walk);
        if (State(rule).Step < ConversationStep.Turns || !world.Exists(order) || !Conversations.IsBesideTalk(world, rule.Id, world.GetParameters(order), world.GetOrderGiver(order)))
        {
            return;
        }
        List<EntityId> started = [];
        world.FindRulesAttachedBy(rule.Id, started);
        foreach (EntityId one in started)
        {
            if (world.GetParameters(one) is Face && world.GetOwner(one) == happened.Body)
            {
                rule.End(one);
                NoteFaced(rule, one);
            }
        }
    }

    private void NoteHarm(RuleContext rule, in HarmOutcome outcome)
    {
        if (_options.IsAttack?.Invoke(rule.World, outcome) == true)
        {
            NoteAttack(rule, outcome);
        }
    }

    private void NoteAttack(RuleContext rule, in HarmOutcome outcome)
    {
        HarmContext context = outcome.Context;
        if ((State(rule).Step >= ConversationStep.Turns || State(rule).GathersParty) && context.Source != default && context.Source != context.Target
            && _options.Script.Find(State(rule).Start)?.EndsWhenAttacked != false)
        {
            rule.Fail(Attacked);
        }
    }
}
