// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;
using Ore.Content;
using Ore.Simulation.Actors;
using Ore.Simulation.Facts;
using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <content>Takes what lasts of an entity, and lays it over a new one.</content>
internal sealed partial class RuleRunner
{
    private static readonly Func<JsonElement> WriteNone = static () => JsonElement.Parse("null");

    // New entities with a record, whose amounts are cut to their maxima once everything that they hold has landed too.
    private readonly List<EntityId> _toCut = [];

    public EntityRecord? TakeRecord(EntityId entity, NewEntity asNew, bool withAmounts)
    {
        Dictionary<string, RecordedValue>? states = null;
        foreach (StateKind kind in _schema.States.Lasting)
        {
            if ((withAmounts || !IsOfAmount(kind)) && (kind == _schema.Facts ? FindChangedFacts(entity, asNew.Facts) : FindChange(kind, entity, FindFirst(asNew, kind, entity))) is { } value)
            {
                (states ??= new(StringComparer.Ordinal)).Add(kind.Name, value);
            }
        }
        List<RecordedRule>? rules = TakeRules(entity, asNew);
        return states is null && rules is null ? null : new EntityRecord { States = states ?? RecordedValue.None, Rules = rules ?? [] };
    }

    // Rules of a new world that go on from a save, until they are attached, with the tick at which they were taken.
    private readonly Dictionary<EntityId, (RecordedRule Rule, long TakenAt)> _fromSave = [];

    /// <summary>Lays what lasted of a world over this new one. Its rules land before anything that is asked for later.</summary>
    public void GoOnFrom(EntityRecord record)
    {
        foreach (StateValue state in ReadLastingStates(record))
        {
            state.GiveTo(Store, _world);
        }
        var uses = new EntityId[record.Rules.Count];
        for (int index = 0; index < uses.Length; index++)
        {
            RecordedRule rule = record.Rules[index];
            EntityId starter = rule.EndsWith is { } place && place >= 0 && place < index ? uses[place] : default;
            if (rule.HasEnded || (rule.EndsWith is not null && starter == default) || ReadParameters(rule) is not { } parameters)
            {
                continue;
            }
            try
            {
                Attach attach = new(_world, parameters) { Source = default(EntityId), Lasts = starter == default ? Lasts.ByItself : Lasts.WithRule };
                AskToAttach(attach, starter, out uses[index]);
                _fromSave.Add(uses[index], (rule, Tick));
            }
            catch (Exception error)
            {
                uses[index] = default;
                Report(rule.Name, default, error);
            }
        }
    }

    /// <summary>Lets a rule of the world that has just been attached go on where a save left it.</summary>
    /// <returns>Whether it came from one, so that it is not told that it was attached.</returns>
    public bool TryGoOn(EntityId use)
    {
        if (_fromSave.Count == 0 || !_fromSave.Remove(use, out (RecordedRule Rule, long TakenAt) saved))
        {
            return false;
        }
        _switchedOff.Remove(use);
        GoOn(use, saved.Rule, (Tick - saved.TakenAt) / (double)TicksPerSecond);
        _goesOn.Add(use);
        return true;
    }

    // Those that go on from a record slept until now, also if whatever has them is awake at once. They may look for what their owner holds, or for others who
    // come with it, so they hear of it only once all that was asked for is there.
    private bool AskToTellWhatGoesOn()
    {
        foreach (EntityId use in _goesOn)
        {
            _asked.Add(new RuleRequest(RuleRequestKind.TellThatItGoesOn, use, default));
        }
        bool isAny = _goesOn.Count > 0;
        _goesOn.Clear();
        return isAny;
    }

    // The last one counts, as when it is made.
    private StateValue? FindFirst(NewEntity asNew, StateKind kind, EntityId entity)
    {
        if (kind == _schema.Pile && asNew.Item is { Count: > 1 and int count })
        {
            return _schema.Pile.WithValue(count * CapacityOf(entity));
        }
        if (kind == _schema.VolumeOff && asNew.Volume is { IsOff: true })
        {
            return _schema.VolumeOff.AsValue();
        }
        for (int index = asNew.States.Count - 1; index >= 0; index--)
        {
            if (asNew.States[index].Kind == kind)
            {
                return asNew.States[index];
            }
        }
        return null;
    }

    // One that content gives and that is at its default is named too, or it would come back as it is given.
    private RecordedValue? FindChangedFacts(EntityId entity, IReadOnlyList<NewFact> given)
    {
        if (AreAsGiven(entity, given))
        {
            return null;
        }
        List<FactEntry> facts = [];
        Store.AddTo(entity, _schema.Facts, facts);
        foreach (NewFact fact in given.Where(static fact => fact.Value != fact.Fact.DefaultValue))
        {
            if (!facts.Exists(entry => entry.Name == fact.Fact.Id.Value))
            {
                facts.Add(FactEntry.Of(fact.Fact, fact.Fact.DefaultValue));
            }
        }
        return new(_schema.Facts.WriteLater(facts), _schema.Facts.Version);
    }

    private bool AreAsGiven(EntityId entity, IReadOnlyList<NewFact> given)
    {
        int asGiven = 0;
        for (int index = 0; index < given.Count; index++)
        {
            NewFact fact = given[index];
            if (fact.Value == fact.Fact.DefaultValue)
            {
                continue;
            }
            if (!Store.TryFind(entity, _schema.Facts, FactEntry.Of(fact.Fact, fact.Value), static (in FactEntry has, in FactEntry wanted) => has == wanted, out _))
            {
                return false;
            }
            asGiven++;
        }
        return asGiven == Store.Entries(entity, _schema.Facts).Count;
    }

    private RecordedValue? FindChange(StateKind kind, EntityId entity, StateValue? asNew)
    {
        try
        {
            return IsAsNew(kind, entity, asNew) ? null : new(kind.TakeLasting(View, Store, entity) ?? WriteNone, kind.Version);
        }
        catch (Exception error)
        {
            Report(kind.Name, default, error);
            return null;
        }
    }

    // An amount that is made full says so with a number above every maximum.
    private bool IsAsNew(StateKind kind, EntityId entity, StateValue? asNew) =>
        asNew is not null && FindAmount(kind) is { } amount && StateKind<double>.TryRead(asNew, out double first) && Store.TryGet(entity, amount.State, out double has)
            && MaximumOf(entity, amount) is { } most
                ? Math.Min(has, most) == Math.Min(first, most)
                : kind.IsAsNew(View, Store, entity, asNew);

    private List<RecordedRule>? TakeRules(EntityId entity, NewEntity asNew)
    {
        // Nearly always it has the rules that it was given, in their order. Only from the first that differs on is there a list of those that are left.
        int next = 0;
        using RentedList<RuleParameters> left = new();
        List<RecordedRule>? rules = null;
        // In the order of the rules that are recorded. Whoever attached a part is older than it.
        using RentedList<EntityId> recorded = new();
        foreach (EntityId use in OwnerRules.Of(entity) ?? _none)
        {
            if (!Exists(use))
            {
                continue;
            }
            (RuleDeclaration declaration, RuleParameters parameters) = Store.Get(use, _schema.Rule);
            EntityId starter = Store.TryGetTarget(use, _schema.EndsWith, out EntityId endsWith) && Exists(endsWith) ? endsWith : default;
            bool isGiven = starter == default && TryTakeGiven(asNew, ref next, left.List, declaration, parameters);
            int place = recorded.List.IndexOf(starter);
            if (starter != default && (place < 0 || Store.Has(use, _schema.WhileAwake)))
            {
                continue;
            }
            bool lasts = Store.Has(use, _schema.Lasting) || IsLasting(declaration, parameters, use) || (starter != default && CanBeRecorded(use, declaration));
            if (lasts && !(isGiven && IsAsNew(use, declaration, parameters)))
            {
                (rules ??= []).Add(new RecordedRule(declaration.Name, new(declaration.WriteParametersLater(parameters), declaration.Version), isGiven || Store.Has(use, _schema.GivenBy))
                {
                    EndsWith = starter == default ? null : place,
                    States = TakeStates(use, declaration),
                });
                recorded.List.Add(use);
            }
        }
        AddLeft(asNew, ref next, left.List);
        foreach (RuleParameters parameters in left.List)
        {
            RuleDeclaration declaration = _schema.RuleOf(parameters);
            if (StaysEnded(declaration, parameters))
            {
                (rules ??= []).Add(new RecordedRule(declaration.Name, new(declaration.WriteParametersLater(parameters), declaration.Version), IsGiven: true) { HasEnded = true });
            }
        }
        return rules;
    }

    // Whoever it is bound to, or keeps by number, is somebody else in another world.
    private bool CanBeRecorded(EntityId use, RuleDeclaration declaration) =>
        !declaration.IsOnlyInPlay && !Store.Has(use, _schema.WhileInside) && Store.Sources(use, _schema.BondOf).Count == 0;

    private static bool TryTakeGiven(NewEntity asNew, ref int next, List<RuleParameters> left, RuleDeclaration declaration, RuleParameters parameters)
    {
        if (next < CountGiven(asNew) && ReferenceEquals(GetGiven(asNew, next), parameters))
        {
            next++;
            return true;
        }
        AddLeft(asNew, ref next, left);
        int same = FindAlike(left, declaration, parameters);
        if (same < 0)
        {
            return false;
        }
        left.RemoveAt(same);
        return true;
    }

    private static int CountGiven(NewEntity asNew) => asNew.Rules.Count + asNew.Given.Count;

    private static RuleParameters GetGiven(NewEntity asNew, int index) =>
        index < asNew.Rules.Count ? asNew.Rules[index] : asNew.Given[index - asNew.Rules.Count].Rule;

    private static void AddLeft(NewEntity asNew, ref int next, List<RuleParameters> left)
    {
        for (int count = CountGiven(asNew); next < count; next++)
        {
            left.Add(GetGiven(asNew, next));
        }
    }

    // Content gives the same object each time, and comparing what is written is slow.
    private static int FindAlike(List<RuleParameters> given, RuleDeclaration declaration, RuleParameters parameters)
    {
        for (int index = 0; index < given.Count; index++)
        {
            if (ReferenceEquals(given[index], parameters))
            {
                return index;
            }
        }
        for (int index = 0; index < given.Count; index++)
        {
            if (declaration.AreAlike(parameters, given[index]))
            {
                return index;
            }
        }
        return -1;
    }

    // One that does something when it is attached would do it again, and what belongs to it needs its place.
    private bool IsAsNew(EntityId use, RuleDeclaration declaration, RuleParameters parameters) =>
        declaration.Rule is not IReactTo<Attached> && !Store.Has(use, _schema.Lasting) && !Store.Has(use, _schema.Duration) && !Store.Has(use, _schema.Timers)
            && Store.Sources(use, _schema.EndsWith).Count == 0
            && IsStateAsNew(declaration, use)
            && Store.Get(use, _schema.Lifetime) == LifetimeOf(new Attach(OwnerOf(use), parameters) { IsOfNewEntity = true });

    private bool IsOfAmount(StateKind kind) => kind == _schema.Life?.ConditionKind || FindAmount(kind) is not null;

    private Amount? FindAmount(StateKind kind)
    {
        for (int index = 0; index < _schema.Amounts.Count; index++)
        {
            if (_schema.Amounts[index].State == kind)
            {
                return _schema.Amounts[index];
            }
        }
        return null;
    }

    private bool IsLasting(RuleDeclaration declaration, RuleParameters parameters, EntityId use)
    {
        try
        {
            return declaration.IsLasting(parameters);
        }
        catch (Exception error)
        {
            Report(declaration.Name, use, error);
            return false;
        }
    }

    private bool StaysEnded(RuleDeclaration declaration, RuleParameters parameters)
    {
        try
        {
            return declaration.StaysEnded(parameters);
        }
        catch (Exception error)
        {
            Report(declaration.Name, default, error);
            return false;
        }
    }

    // The clocks stand still in a record as they do in a rule that sleeps. They count from when it was taken, since another world has other ticks.
    private Dictionary<string, RecordedValue> TakeStates(EntityId use, RuleDeclaration declaration)
    {
        Dictionary<string, RecordedValue> states = new(StringComparer.Ordinal);
        if (declaration.State is { } state && TakeLastingState(declaration, use) is { } lasting)
        {
            states.Add(state.Name, new(lasting, state.Version));
        }
        AddState(states, _schema.Lasting, use);
        AddState(states, _schema.Lifetime, use);
        AddState(states, _schema.NeverAwake, use);
        if (Store.TryGet(use, _schema.Duration, out RuleDuration duration))
        {
            duration = duration.StoppedAt is null ? duration with { StoppedAt = Tick, CountsOn = DurationCountsWhileAsleep(use) } : duration;
            states.Add(_schema.Duration.Name, new(_schema.Duration.Form.WriteLater(duration.Shift(-Tick)), _schema.Duration.Version));
        }
        if (Store.Has(use, _schema.Timers))
        {
            RuleTimer[] timers = [.. ListTimers(use).Select(one => (one.Timer with { StoppedAt = one.Timer.StoppedAt ?? Tick }).Shift(-Tick))];
            states.Add(_schema.Timers.Name, new(_schema.Timers.WriteLater(timers), _schema.Timers.Version));
        }
        return states;
    }

    private Func<JsonElement>? TakeLastingState(RuleDeclaration declaration, EntityId use)
    {
        try
        {
            return declaration.TakeLastingState(View, Store, use);
        }
        catch (Exception error)
        {
            Report(declaration.Name, use, error);
            return null;
        }
    }

    // One that fails is reported when its state is taken.
    private bool IsStateAsNew(RuleDeclaration declaration, EntityId use)
    {
        try
        {
            return declaration.IsStateAsNew(View, Store, use);
        }
        catch (Exception)
        {
            return false;
        }
    }

    private void AddState(Dictionary<string, RecordedValue> states, StateKind kind, EntityId entity)
    {
        if (kind.Take(Store, entity) is { } value)
        {
            states.Add(kind.Name, new(value, kind.Version));
        }
    }

    // What cannot be read any more is left out, and the rest goes on.
    private StateValue? ReadState(string name, RecordedValue recorded)
    {
        try
        {
            return !_schema.States.TryGetKind(name, out StateKind? kind) ? null
                : recorded.Value.ValueKind == JsonValueKind.Null ? kind.AsNone()
                : kind.Read(recorded.Value, recorded.Version) switch
                {
                    ListKind<FactEntry>.Values facts => new KeptFactsValue(_schema.Facts, _schema.FactNames, facts.Are),
                    StateValue value => value,
                };
        }
        catch (Exception error)
        {
            Report(name, default, error);
            return null;
        }
    }

    private StateValue[] ReadLastingStates(EntityRecord record) =>
    [
        .. record.States.Where(one => _schema.States.TryGetKind(one.Key, out StateKind? kind) && kind.IsLasting)
            .Select(one => ReadState(one.Key, one.Value)).OfType<StateValue>(),
    ];

    /// <summary>Finds for each rule that lasted the one that content gives in its place, or adds it.</summary>
    private RecordedRule?[] MatchRules(EntityRecord record, ref RuleParameters[] rules, ref DefinitionId[] givers)
    {
        var recorded = new RecordedRule?[rules.Length];
        List<(RuleParameters Parameters, RecordedRule Rule)> added = [];
        // Those with the same parameters first, or one that has changed would take the place of another.
        List<RecordedRule> changed = [];
        foreach (RecordedRule rule in record.Rules)
        {
            if (rule.IsGiven)
            {
                int same = FindGiven(rules, recorded, rule.Name, rule.Parameters.Value);
                if (same >= 0)
                {
                    recorded[same] = rule;
                }
                else
                {
                    changed.Add(rule);
                }
            }
            else if (ReadParameters(rule) is { } parameters)
            {
                added.Add((parameters, rule));
            }
        }
        foreach (RecordedRule rule in changed)
        {
            int next = FindGiven(rules, recorded, rule.Name, null);
            if (next >= 0)
            {
                recorded[next] = rule;
            }
        }
        int[] kept = [.. Enumerable.Range(0, rules.Length).Where(index => recorded[index] is not { HasEnded: true })];
        rules = [.. kept.Select(PickFrom(rules)), .. added.Select(static one => one.Parameters)];
        givers = [.. kept.Select(PickFrom(givers)), .. added.Select(static _ => default(DefinitionId))];
        return [.. kept.Select(PickFrom(recorded)), .. added.Select(static one => one.Rule)];
    }

    private static Func<int, T> PickFrom<T>(T[] values) => index => values[index];

    private int FindGiven(RuleParameters[] rules, RecordedRule?[] recorded, string name, JsonElement? parameters)
    {
        for (int index = 0; index < rules.Length; index++)
        {
            RuleDeclaration declaration = _schema.RuleOf(rules[index]);
            if (recorded[index] is null && declaration.Name == name
                && (parameters is not { } wanted || JsonElement.DeepEquals(declaration.WriteParameters(rules[index]), wanted)))
            {
                return index;
            }
        }
        return -1;
    }

    private RuleParameters? ReadParameters(RecordedRule rule)
    {
        if (_schema.Declarations.FirstOrDefault(one => one.Name == rule.Name) is not { } declaration)
        {
            return null;
        }
        try
        {
            RuleParameters parameters = declaration.ReadParameters(rule.Parameters.Value, rule.Parameters.Version);
            if (_schema.Content is { } content)
            {
                List<ContentProblem> problems = [];
                declaration.Resolve(content, parameters, problems);
                return problems.Count == 0 ? parameters : throw new InvalidDataException(string.Join(Environment.NewLine, problems));
            }
            return !declaration.HasReference(parameters) ? parameters
                : throw new InvalidDataException($"The rule '{rule.Name}' refers to a definition, so it needs the content.");
        }
        catch (Exception error)
        {
            Report(rule.Name, default, error);
            return null;
        }
    }

    // Among those of the record that are there again.
    private EntityId FindStarter(EntityRecord record, int place, List<(EntityId Use, RecordedRule Rule)> present)
    {
        if (place < 0 || place >= record.Rules.Count)
        {
            return default;
        }
        foreach ((EntityId use, RecordedRule rule) in present)
        {
            if (ReferenceEquals(rule, record.Rules[place]) && Exists(use))
            {
                return use;
            }
        }
        return default;
    }

    /// <summary>Lets a rule that has just been attached go on where the record left it.</summary>
    private void GoOn(EntityId use, RecordedRule rule, double secondsSince)
    {
        (RuleDeclaration declaration, RuleParameters parameters) = Store.Get(use, _schema.Rule);
        Store.Clear(use, _schema.Duration);
        foreach ((string name, RecordedValue state) in rule.States)
        {
            ReadState(name, state)?.GiveTo(Store, use);
        }
        long takenAt = Tick - (long)Math.Round(secondsSince * TicksPerSecond);
        if (Store.TryGet(use, _schema.Duration, out RuleDuration recorded))
        {
            Store.Set(use, _schema.Duration, recorded.Shift(takenAt));
        }
        foreach ((ulong key, RuleTimer timer) in ListTimers(use).ToArray())
        {
            if (declaration.Timers is null || declaration.Timers.IndexOf(timer.Name) < 0)
            {
                Store.Remove(use, _schema.Timers, key);
            }
            else
            {
                Store.Replace(use, _schema.Timers, key, timer.Shift(takenAt));
            }
        }
        // One that was awake before is not told again that it was attached.
        if (!rule.States.ContainsKey(_schema.NeverAwake.Name))
        {
            Store.Clear(use, _schema.NeverAwake);
        }
        SleepReasons reasons = SleepReasonsOf(use);
        if (reasons != SleepReasons.None)
        {
            AdjustDuration(use, reasons);
        }
        else
        {
            if (Store.TryGet(use, _schema.Duration, out RuleDuration duration))
            {
                Store.Set(use, _schema.Duration, duration.Resume(Tick));
            }
            foreach ((ulong key, RuleTimer timer) in ListTimers(use))
            {
                Store.Replace(use, _schema.Timers, key, timer.Resume(Tick));
            }
        }
        if (Store.Has(use, _schema.Strength) && declaration.GetStrength(parameters, Store, use, state: null) is { } strength)
        {
            Store.Set(use, _schema.Strength, strength);
            SettleStrongest(OwnerOf(use));
        }
        NoteChangeOfRule(use);
    }

    // Quietly, as for anything that is created: nobody has had more before. The needs of what the dead wear are judged when they come back, so they are cut then.
    private void CutThoseWithRecords()
    {
        foreach (EntityId entity in _toCut)
        {
            if (Exists(entity) && ConditionOf(entity) == LifeCondition.Dead)
            {
                continue;
            }
            for (int index = 0; index < _schema.Amounts.Count; index++)
            {
                Amount amount = _schema.Amounts[index];
                if (Exists(entity) && Store.TryGet(entity, amount.State, out double stored) && MaximumOf(entity, amount) is { } maximum && stored > maximum)
                {
                    Store.Set(entity, amount.State, maximum);
                }
            }
        }
        _toCut.Clear();
    }
}
