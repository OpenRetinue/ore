// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Content;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Orders;

/// <summary>What became of the button that gives an order. All from one press is one line of the list as long as the answer is the same.</summary>
public enum OrderPress
{
    /// <summary>It was pressed just now, or the order comes from no button.</summary>
    Pressed,

    /// <summary>It was pressed before already. The world is asked again only when that is worth it.</summary>
    Held,

    /// <summary>It was let go. The order is given once more if its place is not the one that the world was asked for last, also in a pause. What lasts only while the button is held, such as
    /// <see cref="ActorOrders.Steer"/>, ends. Otherwise nothing happens.</summary>
    LetGo,
}

/// <param name="By">What gives the order, such as <c>pointer</c>, <c>script</c> or one of several players, or the default.</param>
/// <param name="Press">What became of the button.</param>
/// <param name="With">The <see cref="OrderReply.Number"/> of the first order of the same click, such as for several who are told at once, or 0.</param>
public readonly record struct OrderGiving(DefinitionId By = default, OrderPress Press = default, long With = 0);

/// <param name="Number">The number of the line, by which <see cref="PlayerOrders.TryFind"/> says who was told and how it ended, or 0 if nothing was given.</param>
/// <param name="Refusal">Why it was refused, or null.</param>
/// <param name="IsRepeated">Whether it was given before without a change and with the same answer, so that a player need not be told again.</param>
public readonly record struct OrderReply(long Number, Refusal? Refusal, bool IsRepeated);

/// <summary>What a game wants to be otherwise in <see cref="PlayerOrders"/>.</summary>
public sealed record PlayerOrdersOptions
{
    /// <summary>How many lines are kept. The oldest go first.</summary>
    /// <exception cref="ArgumentOutOfRangeException">It is less than 1.</exception>
    public int Capacity
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
            field = value;
        }
    } = 4096;

    /// <summary>Why somebody takes no orders at all now, or null, such as in a cutscene or on a journey. It is asked before anything else.</summary>
    public Func<WorldView, EntityId, Refusal?>? CheckAny { get; init; }

    /// <summary>Whether the player can give orders to somebody whom somebody else controls, the second, by <see cref="Groups.Controlled"/>, such as to a monster under the spell of the
    /// hero. Without this nobody who is controlled takes orders, and the refusal is <c>ore:controlled</c>.</summary>
    public Func<WorldView, EntityId, EntityId, bool>? CanOrderControlled { get; init; }

    /// <summary>The name of somebody in the list, or the default for their number. Without this it is the one of <see cref="WorldView.TryGetName"/>.</summary>
    public Func<WorldView, EntityId, DefinitionId>? NameOf { get; init; }

    /// <summary>Hears how an order has ended, such as to tell the player that no way leads there. It is called by <see cref="WorldEvents.Deliver"/>.</summary>
    public Action<OrderEntry>? WhenEnded { get; init; }
}

/// <summary>The one way for all that a player orders, from the pointer, the keys, a window or a script, and the list of the last of these orders with their answers.</summary>
/// <remarks>
/// It belongs to the session and not to a world: no save has it, and it goes on with the next world, see <see cref="Begin"/>. An order that the game asks of the world
/// itself works as before and is not in the list. How an order ended is known once <see cref="WorldEvents.Deliver"/> has told it.
/// </remarks>
public sealed class PlayerOrders : IDisposable
{
    // Of a button that stays pressed. Each walk looks for a path, and for a place where nobody can stand each try looks for room.
    private const float LeastMetersToNewPlace = 0.25f;
    internal const double LeastSecondsToNewPlace = 0.1;
    private const float LeastSecondsAfterRefusal = 0.5f;

    private readonly PlayerOrdersOptions _options;
    private readonly OrderEntry[] _entries;
    private readonly Dictionary<(EntityId Who, DefinitionId Kind), LastOrder> _last = [];
    private readonly Dictionary<EntityId, long> _newestOf = [];

    // The lines of the rules that are under way.
    private readonly Dictionary<EntityId, long> _underWay = [];
    private IDisposable? _listening;
    private World? _world;
    private long _newest;

    /// <summary>Makes an empty list. Call <see cref="Begin"/> for a world before the first order.</summary>
    public PlayerOrders(PlayerOrdersOptions? options = null)
    {
        _options = options ?? new();
        _entries = new OrderEntry[_options.Capacity];
    }

    internal World? World => _world;

    /// <summary>The number of the last line.</summary>
    internal long Newest => _newest;

    /// <summary>How many lines there are.</summary>
    public int Count => (int)Math.Min(_newest, _entries.Length);

    /// <summary>Takes a new world, also after a load, and notes it.</summary>
    public void Begin(World world)
    {
        ArgumentNullException.ThrowIfNull(world);
        Dispose();
        _world = world;
        _last.Clear();
        _newestOf.Clear();
        _underWay.Clear();
        Note("a world begins");
        _listening = world.Events.Listen<Ended>(NoteEnd);
    }

    /// <summary>Hears no more how orders end.</summary>
    public void Dispose()
    {
        _listening?.Dispose();
        _listening = null;
    }

    /// <summary>Why an order would be refused now, or null. Ask it for each thing that a click may mean.</summary>
    /// <exception cref="InvalidOperationException">There is no world yet.</exception>
    public Refusal? Check<TOrder>(OrderKind<TOrder> kind, EntityId who, in TOrder order)
        where TOrder : struct
    {
        ArgumentNullException.ThrowIfNull(kind);
        WorldView view = GetWorld().View;
        return CheckAny(view, kind, who) ?? kind.Check(view, who, order);
    }

    /// <summary>Gives an order, lands it as <see cref="World.Land"/> does with whatever else waits, and notes it with its answer.</summary>
    /// <param name="kind">What kind of order.</param>
    /// <param name="who">Who is told. Whoever gives an order that ends another names who was told then, since somebody else may lead now.</param>
    /// <param name="order">What the order says.</param>
    /// <param name="giving">Who gives it, and how.</param>
    /// <exception cref="InvalidOperationException">There is no world yet, or it is in the middle of a step.</exception>
    public OrderReply Give<TOrder>(OrderKind<TOrder> kind, EntityId who, in TOrder order, in OrderGiving giving = default)
        where TOrder : struct
    {
        ArgumentNullException.ThrowIfNull(kind);
        World world = GetWorld();
        OrderNote note = kind.Describe(world.View, order);
        bool wasGiven = TryFindLast(kind.Name, who, note, giving, out LastOrder last);
        EntityId present = wasGiven && kind.LastsWhileHeld ? EntryOf(last.Number).Started : default;
        if (giving.Press == OrderPress.LetGo)
        {
            EndPresent(world, present);
        }
        if (giving.Press == OrderPress.LetGo && !wasGiven)
        {
            return default;
        }
        if (wasGiven && giving.Press != OrderPress.Pressed && !IsDue(world, last, note, giving.Press, kind.RepeatsWhileHeld, kind.LastsWhileHeld))
        {
            EntryOf(last.Number) = EntryOf(last.Number) with { LastStep = world.Tick };
            return new(last.Number, last.Refusal, IsRepeated: true);
        }
        // Such as a potion, which is gone once it is drunk.
        (DefinitionId targetName, DefinitionId receiverName) = (NameOf(world.View, note.Target), NameOf(world.View, note.Receiver));
        EntityId started = default;
        Refusal? refusal = CheckAny(world.View, kind, who) ?? kind.Give(world, who, order, out started);
        if (refusal is not null)
        {
            EndPresent(world, present);
        }
        long? dueAt = refusal is not null && kind.GetSecondsToWait(refusal) is { } seconds
            ? world.Tick + Math.Max(1, (long)Math.Ceiling(Math.Min(seconds, LeastSecondsAfterRefusal) * world.TicksPerSecond)) : null;
        if (dueAt is not null && wasGiven && giving.Press == OrderPress.Held && EntryOf(last.Number).Answer == OrderAnswer.Taken)
        {
            EntryOf(last.Number) = EntryOf(last.Number) with { LastStep = world.Tick };
            _last[(who, kind.Name)] = new(last.Number, world.Tick, refusal) { DueAt = dueAt };
            return new(last.Number, refusal, IsRepeated: true);
        }
        // The same step a second time, such as two potions, is done twice.
        bool isAnotherStep = world.View.IsWaitingStep(started) && wasGiven && EntryOf(last.Number).Started != started;
        bool isAgain = wasGiven && !isAnotherStep && HasAnswer(last.Number, refusal);
        long number = isAgain ? last.Number : ++_newest;
        Write(world, isAgain ? EntryOf(number) : NewEntry(world, number, kind.Name, who, giving.By, giving.With) with { TargetName = targetName, ReceiverName = receiverName }, note, started, refusal);
        _last[(who, kind.Name)] = _last[(who, kind.Name)] with { DueAt = dueAt };
        return new(number, refusal, isAgain);
    }

    /// <summary>Gives an order to several together, lands it, and notes it with its answers: a line for each, with the number of the first of them as <see cref="OrderEntry.With"/>
    /// of the others. If nobody does it for a reason that they share, such as that there is no room for all, that is one line.</summary>
    /// <param name="kind">What kind of order.</param>
    /// <param name="who">Who is told. While a button stays pressed, the first of them has to stay the same.</param>
    /// <param name="order">What the order says.</param>
    /// <param name="giving">Who gives it, and how.</param>
    /// <returns>The number of the first line, and why nobody does it. If only some are refused, their lines say why, see <see cref="FindWith"/>.</returns>
    /// <exception cref="ArgumentException">Nobody is told.</exception>
    /// <exception cref="InvalidOperationException">There is no world yet, or it is in the middle of a step.</exception>
    public OrderReply Give<TOrder>(SharedOrderKind<TOrder> kind, IReadOnlyList<EntityId> who, in TOrder order, in OrderGiving giving = default)
        where TOrder : struct
    {
        ArgumentNullException.ThrowIfNull(kind);
        ArgumentNullException.ThrowIfNull(who);
        ArgumentOutOfRangeException.ThrowIfZero(who.Count, nameof(who));
        World world = GetWorld();
        OrderNote note = kind.Describe(order);
        bool wasGiven = TryFindLast(kind.Name, who[0], note, giving, out LastOrder last);
        if (giving.Press == OrderPress.LetGo && !wasGiven)
        {
            return default;
        }
        if (wasGiven && giving.Press != OrderPress.Pressed && !IsDue(world, last, note, giving.Press, repeats: false, lasts: false))
        {
            for (int index = 0; index < who.Count; index++)
            {
                if (_last.TryGetValue((who[index], kind.Name), out LastOrder one) && IsKept(one.Number) && (index == 0 || EntryOf(one.Number).With == last.Number))
                {
                    EntryOf(one.Number) = EntryOf(one.Number) with { LastStep = world.Tick };
                }
            }
            return new(last.Number, last.Refusal, IsRepeated: true);
        }
        var answers = new SharedOrderAnswer[who.Count];
        for (int index = 0; index < answers.Length; index++)
        {
            answers[index] = new(default, _options.CheckAny?.Invoke(world.View, who[index]) ?? CheckControl(world.View, who[index]));
        }
        Refusal? refusal = kind.Give(world, who, order, answers);
        if (refusal is not null)
        {
            answers = [new(default, refusal)];
        }
        else if (Array.TrueForAll(answers, static answer => answer.Refusal is not null))
        {
            refusal = answers[0].Refusal;
        }
        bool isAgain = wasGiven && HasAnswer(last.Number, answers[0].Refusal);
        long first = isAgain ? last.Number : _newest + 1;
        for (int index = 0; index < answers.Length; index++)
        {
            (EntityId started, Refusal? why) = answers[index];
            // The others go on with their lines only as long as the first does, so that all of one press belong together.
            bool goesOn = index == 0 ? isAgain
                : isAgain && TryFindLast(kind.Name, who[index], note, giving, out last) && EntryOf(last.Number).With == first && HasAnswer(last.Number, why);
            long number = goesOn ? last.Number : ++_newest;
            Write(world, goesOn ? EntryOf(number) : NewEntry(world, number, kind.Name, who[index], giving.By, index == 0 ? giving.With : first), note, started, why);
        }
        _last[(who[0], kind.Name)] = new(first, world.Tick, refusal);
        return new(first, refusal, isAgain);
    }

    /// <summary>Adds a line that is no order, such as which window was opened. It is kept as it is, so give the same text and do not put one together each time.</summary>
    public void Note(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        long step = _world?.Tick ?? 0;
        EntryOf(++_newest) = new() { Number = _newest, FirstStep = step, LastStep = step, Text = text };
    }

    /// <summary>Finds a line by its number, unless it is too old.</summary>
    public bool TryFind(long number, out OrderEntry entry)
    {
        bool isKept = IsKept(number);
        entry = isKept ? EntryOf(number) : default;
        return isKept;
    }

    /// <summary>Finds the lines of one click: the one with the number and those that name it as <see cref="OrderEntry.With"/>, such as to see whether all who were sent have arrived.</summary>
    /// <param name="number">The number of the first of them.</param>
    /// <param name="found">Gets them in place of what it has, the oldest first.</param>
    public void FindWith(long number, List<OrderEntry> found)
    {
        ArgumentNullException.ThrowIfNull(found);
        found.Clear();
        // No line names a later one.
        for (long each = Math.Max(number, _newest - Count + 1); number > 0 && each <= _newest; each++)
        {
            if (each == number || EntryOf(each).With == number)
            {
                found.Add(EntryOf(each));
            }
        }
    }

    /// <summary>Gives all lines, the oldest first.</summary>
    /// <param name="found">Gets them in place of what it has.</param>
    public void CopyTo(List<OrderEntry> found)
    {
        ArgumentNullException.ThrowIfNull(found);
        found.Clear();
        for (long number = _newest - Count + 1; number <= _newest; number++)
        {
            found.Add(EntryOf(number));
        }
    }

    /// <summary>Writes the lines for the report of a fault, the oldest first.</summary>
    /// <param name="writer">Gets them.</param>
    /// <param name="most">How many of the last ones, such as for a log.</param>
    public void WriteTo(TextWriter writer, int most = int.MaxValue)
    {
        ArgumentNullException.ThrowIfNull(writer);
        for (long number = _newest - Math.Min(Count, most) + 1; number <= _newest; number++)
        {
            writer.WriteLine(EntryOf(number).ToString());
        }
    }

    private World GetWorld() => _world ?? throw new InvalidOperationException("No world has begun.");

    private bool IsKept(long number) => number > 0 && number <= _newest && number > _newest - _entries.Length;

    private bool TryFindLast(DefinitionId kind, EntityId who, in OrderNote note, in OrderGiving giving, out LastOrder last) =>
        _last.TryGetValue((who, kind), out last) && IsKept(last.Number) && IsLike(EntryOf(last.Number), note, giving);

    private bool HasAnswer(long number, Refusal? refusal) =>
        EntryOf(number) is var entry && (entry.Answer == OrderAnswer.Taken ? refusal is null : refusal is not null && refusal.Kind == entry.WhyKind);

    private OrderEntry NewEntry(World world, long number, DefinitionId kind, EntityId who, DefinitionId by, long with) => new()
    {
        Number = number,
        FirstStep = world.Tick,
        With = with,
        By = by,
        Kind = kind,
        Who = who,
        WhoName = NameOf(world.View, who),
    };

    private void Write(World world, in OrderEntry entry, in OrderNote note, EntityId started, Refusal? refusal)
    {
        EntryOf(entry.Number) = entry with
        {
            LastStep = world.Tick,
            Times = entry.Times + 1,
            Answer = refusal is null ? OrderAnswer.Taken : OrderAnswer.Refused,
            Note = note,
            Started = started,
            End = null,
            EndStep = 0,
            Why = refusal is null ? default : RefusalNote.From(refusal),
        };
        _last[(entry.Who, entry.Kind)] = new(entry.Number, world.Tick, refusal);
        _newestOf[entry.Who] = entry.Number;
        if (started != default)
        {
            _underWay[started] = entry.Number;
        }
    }

    private static void EndPresent(World world, EntityId present)
    {
        if (world.Exists(present))
        {
            world.End(present);
            world.Land();
        }
    }

    private void NoteEnd(WorldEvent<Ended> happened)
    {
        // What a held button has started may have been replaced by what it started later, which is on the same line.
        if (_underWay.Remove(happened.Rule, out long number) && IsKept(number) && EntryOf(number).Started == happened.Rule)
        {
            Refusal? why = happened.Event.Why;
            EntryOf(number) = EntryOf(number) with { End = happened.Event.Reason, EndStep = happened.Tick, Why = why is null ? default : RefusalNote.From(why) };
            _options.WhenEnded?.Invoke(EntryOf(number));
        }
    }

    private ref OrderEntry EntryOf(long number) => ref _entries[number % _entries.Length];

    private Refusal? CheckAny<TOrder>(WorldView view, OrderKind<TOrder> kind, EntityId who)
        where TOrder : struct => kind.IgnoresCheckAny ? null : _options.CheckAny?.Invoke(view, who) ?? CheckControl(view, who);

    private Refusal? CheckControl(WorldView view, EntityId who) =>
        !view.Exists(who) || view.GetSideOf(who) is var by && by == who || _options.CanOrderControlled?.Invoke(view, who, by) == true ? null
            : Refusal.With("somebody else controls them", new("ore:controlled"), about: by);

    private DefinitionId NameOf(WorldView view, EntityId who) =>
        !view.Exists(who) ? default : _options.NameOf is { } nameOf ? nameOf(view, who) : view.TryGetName(who, out DefinitionId name) ? name : default;

    // What is held may take turns with another button. Without one, an order that comes after another or after its end is a new one. What starts nothing is done at once.
    private bool IsLike(in OrderEntry before, in OrderNote note, in OrderGiving giving) =>
        before.By == giving.By
        && (giving.Press == OrderPress.Pressed ? before.Note == note && before.End is null && (before.Started != default || before.Answer == OrderAnswer.Refused) && _newestOf[before.Who] == before.Number
            : before.Note with { Place = note.Place } == note);

    private bool IsDue(World world, in LastOrder last, in OrderNote note, OrderPress press, bool repeats, bool lasts)
    {
        ref OrderEntry before = ref EntryOf(last.Number);
        if (press == OrderPress.LetGo)
        {
            return note.Place != before.Note.Place;
        }
        if (lasts)
        {
            return true;
        }
        if (last.DueAt is { } dueAt)
        {
            return world.Tick >= dueAt;
        }
        float seconds = (float)(world.Tick - last.AskedAt) / world.TicksPerSecond;
        bool hasMoved = note.Place is { } place && before.Note.Place is { } old && Vector3.Distance(place, old) >= LeastMetersToNewPlace;
        return (seconds >= LeastSecondsAfterRefusal && before.Answer == OrderAnswer.Refused)
            || (seconds >= LeastSecondsToNewPlace && (hasMoved || (repeats && before.Started != default && !world.Exists(before.Started))));
    }

    // The refusal is only the last one of each who was told, for each kind.
    private readonly record struct LastOrder(long Number, long AskedAt, Refusal? Refusal)
    {
        // The step in which the world is worth asking again, if the refusal says so.
        public long? DueAt { get; init; }
    }
}
