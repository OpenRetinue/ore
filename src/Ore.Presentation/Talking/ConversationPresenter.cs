// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Diagnostics.CodeAnalysis;
using Ore.Dialogue;
using Ore.Presentation.Debugging;
using Ore.Simulation;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Presentation.Talking;

/// <summary>Keeps what a game shows of talks: the page of the talk the player takes part in, and the lines that others say in passing.
/// It reads the script only when a talk changes, whether it is by a step, an end or a load, so a window can read it for each picture.</summary>
public sealed class ConversationPresenter : IDisposable
{
    private static readonly IReadOnlyDictionary<EntityId, string> NoSubtitles = new Dictionary<EntityId, string>();

    private readonly Conversations _conversations;
    private readonly Func<WorldView, ConversationView, bool> _isPlayers;
    private readonly FaultLog? _faults;
    private readonly Dictionary<EntityId, ConversationView> _views = [];
    private readonly HashSet<EntityId> _stale = [];
    private readonly List<IDisposable> _listening = [];
    private World? _world;
    private bool _isChanged = true;

    /// <param name="conversations">The talks of the game.</param>
    /// <param name="isPlayers">Tells whether a talk is the one of the player, such as by who speaks. Of those that are, a talk that has
    /// seconds for each line is not given as a page, but as subtitles, since it is meant to be seen from a distance.</param>
    /// <param name="faults">Gets the exception of <paramref name="isPlayers"/>. The talk is asked about again at the next <see cref="Update"/>, and until then the talk of the player stays that.
    /// Without it the exception is thrown.</param>
    public ConversationPresenter(Conversations conversations, Func<WorldView, ConversationView, bool> isPlayers, FaultLog? faults = null)
    {
        ArgumentNullException.ThrowIfNull(conversations);
        ArgumentNullException.ThrowIfNull(isPlayers);
        (_conversations, _isPlayers, _faults) = (conversations, isPlayers, faults);
    }

    /// <summary>The talk of the player, or null if there is none or it is at an end. With several, the one that was there stays until it ends.</summary>
    public ConversationView? Player { get; private set; }

    /// <summary>What to show of the talk of the player, or null if there is nothing to show.</summary>
    public PresentedPage? Page { get; private set; }

    /// <summary>Tells whether the talk of the player asks that nothing else goes on. To stop the world is up to the game.</summary>
    public bool WantsWorldStopped => Player?.Settings.StopsWorld == true;

    /// <summary>The line that each speaker is at, for talks that have seconds for each line. It is for a bubble or a line of subtitles.</summary>
    public IReadOnlyDictionary<EntityId, string> Subtitles { get; private set; } = NoSubtitles;

    /// <summary>Reads the talks of a world from now on, and forgets the one before. Call it for each world, including one that is loaded.</summary>
    public void Attach(World world)
    {
        ArgumentNullException.ThrowIfNull(world);
        Dispose();
        _world = world;
        _listening.Add(world.Events.Listen<PauseChanged>(happened => Refresh(happened.Event.Talk)));
        _listening.Add(world.Events.Listen<Ended>(happened =>
        {
            _isChanged |= _views.Remove(happened.Rule);
            _stale.Remove(happened.Rule);
        }));
        List<EntityId> talks = [];
        world.View.FindRules<Conversation>(talks);
        _views.Clear();
        _stale.Clear();
        foreach (EntityId talk in talks)
        {
            _stale.Add(talk);
        }
        _isChanged = true;
    }

    /// <summary>Brings what it gives up to date. Call it once for each picture, after events were delivered.</summary>
    public void Update()
    {
        if (_world is not { } world)
        {
            return;
        }
        foreach (EntityId talk in _stale)
        {
            _isChanged = true;
            if (_conversations.TryGetView(world.View, talk, out ConversationView? view) && view is not null)
            {
                _views[talk] = view;
            }
            else
            {
                _views.Remove(talk);
            }
        }
        _stale.Clear();
        if (!_isChanged)
        {
            return;
        }
        // The game is asked before anything changes, or the page would be gone after an exception.
        bool isToAskAgain = false;
        ConversationView? player = null;
        Dictionary<EntityId, string>? subtitles = null;
        foreach (ConversationView view in _views.Values)
        {
            if (view.Settings.SecondsPerLine is not null)
            {
                if (view.Waits is LinePause { Line: var line } && view.GetSpeaker(line) is var speaker && speaker != default)
                {
                    (subtitles ??= [])[speaker] = line.Text;
                }
            }
            else if (IsPlayers(world.View, view, ref isToAskAgain) && (player is null || (view.Talk == Player?.Talk && player.Talk != Player.Talk)))
            {
                player = view;
            }
        }
        (_isChanged, Player) = (isToAskAgain, player);
        Subtitles = subtitles ?? NoSubtitles;
        Page = Player is null ? null : Present(Player);
    }

    /// <summary>Gives the request to go on after a line, for <see cref="Conversations.GoOn"/> or as an order by <see cref="Conversations.GoOnOrder"/>.</summary>
    /// <param name="request">The request.</param>
    /// <param name="refusal">Why the talk does not go on so now, such as while there are answers to choose from, or null.</param>
    public bool TryGetGoOn(out GoOn request, [NotNullWhen(false)] out Refusal? refusal) => IsTaken(request = Player?.GoOn() ?? default, out refusal);

    /// <summary>Gives the request to choose an answer, for <see cref="Conversations.GoOn"/> or as an order by <see cref="Conversations.GoOnOrder"/>.</summary>
    /// <param name="answer">Its number from 0.</param>
    /// <param name="request">The request.</param>
    /// <param name="refusal">Why it cannot be chosen now, such as since there is no such answer or it is closed, or null. What the text says of a closed one is
    /// <see cref="PresentedAnswer.WhyClosed"/>.</param>
    public bool TryGetAnswer(int answer, out GoOn request, [NotNullWhen(false)] out Refusal? refusal) => IsTaken(request = Player?.Answer(answer) ?? default, out refusal);

    /// <summary>Goes on after a line, by the request of <see cref="TryGetGoOn"/>.</summary>
    /// <returns>False if the talk does not go on so now.</returns>
    public bool GoOn() => TryGetGoOn(out GoOn request, out _) && Ask(request);

    /// <summary>Chooses an answer, by the request of <see cref="TryGetAnswer"/>.</summary>
    /// <param name="answer">Its number from 0.</param>
    /// <returns>False if it cannot be chosen now.</returns>
    public bool Answer(int answer) => TryGetAnswer(answer, out GoOn request, out _) && Ask(request);

    /// <summary>Ends the talk of the player at once, as somebody does who walks away.</summary>
    public bool BreakOff()
    {
        if (_world is null || Player is null)
        {
            return false;
        }
        _world.End(Player.Talk, EndReason.Cancelled);
        return true;
    }

    /// <summary>Stops listening to the world and forgets the talk, the page and the subtitles.</summary>
    public void Dispose()
    {
        foreach (IDisposable listening in _listening)
        {
            listening.Dispose();
        }
        _listening.Clear();
        _world = null;
        _views.Clear();
        _stale.Clear();
        Player = null;
        Page = null;
        Subtitles = NoSubtitles;
    }

    // The world knows whether the talk is still where the page is.
    private bool IsTaken(in GoOn request, [NotNullWhen(false)] out Refusal? refusal)
    {
        refusal = _world is null || Player is null ? Refusal.Gone : _world.Check(_conversations.GoOn, request);
        return refusal is null;
    }

    private bool Ask(in GoOn request)
    {
        _world!.Request(_conversations.GoOn, request);
        return true;
    }

    private bool IsPlayers(WorldView world, ConversationView view, ref bool isToAskAgain)
    {
        try
        {
            return _isPlayers(world, view);
        }
        catch (Exception error) when (_faults is not null)
        {
            _faults.Write(view.Talk, _isPlayers, error);
            isToAskAgain = true;
            return view.Talk == Player?.Talk;
        }
    }

    private void Refresh(EntityId talk) => _stale.Add(talk);

    private static PresentedPage? Present(ConversationView view)
    {
        switch (view.Waits)
        {
            case LinePause { Line: var line }:
                return Compose(view, line, line.Text, []);
            case ChoicePause choice:
                return Compose(view, choice.Line, choice.Line?.Text ?? "", [.. choice.Answers.Select(answer => new PresentedAnswer(answer.Line.Text, answer.IsOpen, answer.WhyClosed) { Marks = answer.Line.Marks })]);
            default:
                return null;
        }
    }

    private static PresentedPage Compose(ConversationView view, ScriptLine? line, string text, IReadOnlyList<PresentedAnswer> answers)
    {
        EntityId speaker = line is null ? default : view.GetSpeaker(line);
        return new(view.Talk, view.Pause, speaker, line?.Speaker, text, answers) { Id = line?.Id, Tags = line?.Tags ?? [], Marks = line?.Marks ?? [] };
    }
}
