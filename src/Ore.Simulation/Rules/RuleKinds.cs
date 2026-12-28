// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Rules;

/// <summary>Which rules answer a kind of call, by the interface that the call casts to. The answer is the runtime's own test for
/// the cast, and what the rule says of an event by <see cref="Rule.Hears"/>, worked out once for each rule and interface.</summary>
internal sealed class RuleKinds
{
    // Room for more kinds than most games ask for, since some are first asked for late.
    private readonly Dictionary<Type, int> _numbers = new(256);

    private readonly HashSet<Type> _ofAnyRule;

    // Made for every rule at the start, so that a question about one that nobody had before makes nothing.
    private readonly Dictionary<Rule, RuleAnswers> _ofRules = [];

    /// <param name="rules">All rules that can be asked about.</param>
    /// <param name="ofAnyRule">What <see cref="FindAnswered"/> found for them.</param>
    public RuleKinds(IEnumerable<Rule> rules, HashSet<Type> ofAnyRule)
    {
        _ofAnyRule = ofAnyRule;
        foreach (Rule rule in rules)
        {
            _ofRules.TryAdd(rule, new RuleAnswers());
        }
    }

    /// <summary>Finds the kinds of call that any of the rules answers. Most kinds are answered by none, and are not among them.</summary>
    public static HashSet<Type> FindAnswered(IEnumerable<Rule> rules) =>
        [.. rules.SelectMany(static rule => rule.GetType().GetInterfaces().Where(kind => IsAnswered(rule, kind)))];

    /// <summary>The number of a kind, counted from 0 in the order in which they were first asked for.</summary>
    public int NumberOf(Type kind)
    {
        if (!_numbers.TryGetValue(kind, out int number))
        {
            number = _numbers.Count;
            _numbers.Add(kind, number);
        }
        return number;
    }

    public bool Answers(Rule rule, Type kind) => Answers(rule, kind, NumberOf(kind));

    /// <param name="rule">The rule.</param>
    /// <param name="kind">The kind of call.</param>
    /// <param name="number">Its number.</param>
    public bool Answers(Rule rule, Type kind, int number)
    {
        RuleAnswers answers = _ofRules[rule];
        if (!answers.Known.Contains(number))
        {
            answers.Known.Add(number);
            if (IsAnswered(rule, kind))
            {
                answers.Yes.Add(number);
            }
        }
        return answers.Yes.Contains(number);
    }

    /// <summary>Whether any rule at all answers a kind of call, attached or not.</summary>
    public bool HasAny(Type kind) => _ofAnyRule.Contains(kind);

    private static bool IsAnswered(Rule rule, Type kind) =>
        kind.IsInstanceOfType(rule) && (!IsOfEvent(kind) || rule.Hears(kind.GenericTypeArguments[0]));

    private static bool IsOfEvent(Type kind) => kind.IsGenericType && kind.GetGenericTypeDefinition() is { } generic && (generic == typeof(IReactTo<>) || generic == typeof(IReactInRole<,>));

    private sealed class RuleAnswers
    {
        public KindSet Known { get; } = new();

        public KindSet Yes { get; } = new();
    }
}

/// <summary>A set of kinds of call by their numbers, with one bit for each.</summary>
internal sealed class KindSet
{
    private ulong[] _words = new ulong[4];

    public bool Contains(int kind) => kind >> 6 < _words.Length && (_words[kind >> 6] & (1UL << kind)) != 0;

    public void Add(int kind)
    {
        if (kind >> 6 >= _words.Length)
        {
            Array.Resize(ref _words, (kind >> 6) + 1);
        }
        _words[kind >> 6] |= 1UL << kind;
    }

    public void Clear() => Array.Clear(_words);
}
