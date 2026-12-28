// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Dialogue;

/// <summary>Reads the talks of a world and lets them go on.</summary>
public sealed class Conversations
{
    private static readonly Refusal NotNow = new("the talk does not wait for that") { Kind = new("dialogue:not-now") };

    private readonly ConversationOptions _options;
    private readonly ConditionKind _talks;
    private readonly ListKind<ScriptCount> _counts;

    internal Conversations(ConversationOptions options, ConditionKind talks, ConditionKind holds, ListKind<ScriptCount> counts)
    {
        (_options, _talks, Holds, _counts) = (options, talks, holds, counts);
        GoOnOperation = new GoOnOperation(this);
    }

    /// <summary>The claim on everybody whom a talk holds.</summary>
    public ConditionKind Holds { get; }

    /// <summary>Lets a talk go on. To break one off, end its rule with <see cref="World.End"/>.</summary>
    public Operation<GoOn, GoOn> GoOn => GoOnOperation;

    /// <summary>The order of a player to walk up to somebody and talk to them, for <see cref="PlayerOrders"/>. It is done when the talk is over.</summary>
    public OrderKind<TalkOrder> TalkOrder { get; } = new TalkOrders();

    /// <summary>The order of a player to go on after a line or to choose an answer, for <see cref="PlayerOrders"/>. It is taken although all others are refused during a talk.</summary>
    public OrderKind<GoOn> GoOnOrder => field ??= new GoOnOrders(this);

    internal GoOnOperation GoOnOperation { get; }

    /// <summary>Finds the talk that somebody takes part in, in any role, and returns false if there is none. While the speaker still walks up,
    /// there is none.</summary>
    public bool TryFind(WorldView world, EntityId who, out EntityId talk)
    {
        ArgumentNullException.ThrowIfNull(world);
        ReadOnlySpan<HeldClaim> claims = world.GetClaims(who, _talks);
        talk = claims.IsEmpty ? default : world.GetAttachedBy(claims[0].Rule);
        return talk != default;
    }

    /// <summary>Gives what a talk waits for, and returns false for one that has not begun, that something interrupts, or whose text has
    /// changed. The text is gone through for this, so ask again when <see cref="PauseChanged"/> is told and not for each picture.</summary>
    public bool TryGetView(WorldView world, EntityId talk, out ConversationView? view)
    {
        ArgumentNullException.ThrowIfNull(world);
        view = null;
        if (!TryGetState(world, talk, out ConversationState state) || !world.IsAwake(talk))
        {
            return false;
        }
        try
        {
            view = new ConversationView(talk, state.Pause, Look(state), SettingsOf(state.Start), CastOf(world, state).ToDictionary(one => one.Role, one => one.Who));
            return true;
        }
        catch (ScriptChangedException)
        {
            return false;
        }
    }

    /// <summary>Finds the number of the pause at which a talk waits, or null if it has not begun. It costs little, so ask it to learn whether <see cref="TryGetView"/> has something new.</summary>
    public static int? FindPause(WorldView world, EntityId talk)
    {
        ArgumentNullException.ThrowIfNull(world);
        return TryGetState(world, talk, out ConversationState state) ? state.Pause : null;
    }

    /// <summary>Ends all talks whose text has changed since they were saved. Call it after <see cref="World.Load"/>.</summary>
    /// <returns>The nodes at which they were.</returns>
    public IReadOnlyList<string> EndChanged(World world)
    {
        ArgumentNullException.ThrowIfNull(world);
        List<EntityId> talks = [];
        world.View.FindRules<Conversation>(talks);
        List<string> changed = [];
        foreach (EntityId talk in talks)
        {
            if (TryGetState(world.View, talk, out ConversationState state))
            {
                try
                {
                    _ = SettingsOf(state.Start);
                    _ = Look(state);
                }
                catch (ScriptChangedException)
                {
                    changed.Add(state.Node);
                    world.End(talk, EndReason.Failed, TextChanged);
                }
            }
        }
        return changed;
    }

    internal static bool IsClipWithEnd(RuleParameters order) => order is Animate { Loops: false, KeepsPose: false };

    /// <summary>Whether an order goes on beside a talk since both come from one scene. A brain or a trigger that gives another order has changed its mind.</summary>
    /// <param name="world">Reads the world.</param>
    /// <param name="talk">The talk.</param>
    /// <param name="order">What is ordered.</param>
    /// <param name="giver">Who gives the order.</param>
    internal static bool IsBesideTalk(WorldView world, EntityId talk, RuleParameters order, EntityId giver) =>
        order is TurnTo or MoveTo && world.GetAttachedBy(talk) is var by && world.Exists(by) && world.GetParameters(by) is IPartOfGiver scene && scene.Giver == giver;

    /// <summary>The same for the talk that somebody takes part in.</summary>
    internal static bool IsBesideTalk(WorldView world, in Attach order, ConditionKind talks) =>
        world.GetClaims(order.Owner, talks) is { IsEmpty: false } claims && IsBesideTalk(world, world.GetAttachedBy(claims[0].Rule), order.Parameters, world.GetOrderGiver(order));

    /// <summary>Why a save cannot be taken: somebody of the party talks.</summary>
    internal Refusal? CheckSave(SaveScope scope)
    {
        foreach (EntityId who in scope.Party)
        {
            if (TryFind(scope.World, who, out EntityId talk))
            {
                return new Refusal("somebody of the party is in the talk '{Subject}'")
                {
                    Kind = new("dialogue:has-party"),
                    Subject = TryGetState(scope.World, talk, out ConversationState state) ? state.Node : null,
                    About = who,
                };
            }
        }
        return null;
    }

    internal static Refusal TextChanged { get; } = new("the text has changed") { Kind = new("dialogue:text-changed") };

    internal Refusal? CheckGoOn(in GoOn request, WorldView world)
    {
        if (!TryGetState(world, request.Talk, out ConversationState state) || !world.IsAwake(request.Talk) || state.Pause != request.Pause)
        {
            return NotNow;
        }
        if (request.Answer is not { } answer)
        {
            return state.Kind == PauseKind.Line ? null : NotNow;
        }
        try
        {
            return Look(state) is ChoicePause choice && answer >= 0 && answer < choice.Answers.Count && choice.Answers[answer].IsOpen ? null
                : NotNow;
        }
        catch (ScriptChangedException)
        {
            return TextChanged;
        }
    }

    internal float GetCount(WorldView world, string name)
    {
        List<ScriptCount> counts = [];
        world.GetList(world.Entity, _counts, counts);
        return counts.Find(one => one.Name == name).Count;
    }

    internal ConversationSettings SettingsOf(string node) => _options.Script.Find(node) ?? throw new ScriptChangedException($"'{node}' is gone");

    internal static IReadOnlyList<CastMember> CastOf(WorldView world, ConversationState state) =>
        world.TryResolve(state.Cast, out EntityId part) ? ((TakesPart)world.GetParameters(part)).Cast! : [];

    /// <summary>The part of the text at which a talk is, or null.</summary>
    internal static string? FindNode(WorldView world, EntityId talk) => TryGetState(world, talk, out ConversationState state) ? state.Node : null;

    private static bool TryGetState(WorldView world, EntityId talk, out ConversationState state)
    {
        state = default;
        return world.Exists(talk) && world.GetParameters(talk) is Conversation && world.TryGetState(talk, out state)
            && state.Step == ConversationStep.Talks;
    }

    private ScriptPause Look(ConversationState state)
    {
        ScriptStep step = _options.Script.Run(state.Place, NoWorld.Instance);
        return step.Place.Log.Count == state.Place.Log.Count ? step.Pause : throw new ScriptChangedException($"'{state.Node}' goes on elsewhere");
    }

    // A talk that stands at a pause has read everything before it.
    private sealed class NoWorld : IScriptWorld
    {
        public static readonly NoWorld Instance = new();

        public RandomNumbers Random => throw Changed();

        public float Read(string name) => throw Changed();

        public float Ask(string name, string id, string? second = null) => throw Changed();

        public bool IsHere(string role) => throw Changed();

        public void SetFact(string name, float value) => throw Changed();

        public float GetCount(string name) => throw Changed();

        public void SetCount(string name, float count) => throw Changed();

        private static ScriptChangedException Changed() => new("It reads something that it has not read before.");
    }
}
