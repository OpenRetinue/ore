// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Rules;

/// <summary>The timers that a rule reacts to. A save and the storage know them by name.</summary>
internal abstract class RuleTimers
{
    /// <summary>The names, in the order in which timers due on the same tick come.</summary>
    public abstract IReadOnlyList<string> Names { get; }

    public abstract void Tell(Rule rule, RuleContext context, int index, int times);

    public int IndexOf(string name)
    {
        for (int index = 0; index < Names.Count; index++)
        {
            if (Names[index] == name)
            {
                return index;
            }
        }
        return -1;
    }

    /// <summary>The timers of a rule, or null when it reacts to none.</summary>
    /// <exception cref="ArgumentException">It reacts to several types of timer.</exception>
    public static RuleTimers? Of(Rule rule)
    {
        Type[] types =
        [
            .. rule.GetType().GetInterfaces()
                .Where(type => type.IsGenericType && type.GetGenericTypeDefinition() == typeof(IReactToTimer<>))
                .Select(type => type.GetGenericArguments()[0]),
        ];
        return types.Length switch
        {
            0 => null,
            1 => (RuleTimers)Activator.CreateInstance(typeof(RuleTimers<>).MakeGenericType(types))!,
            _ => throw new ArgumentException($"{rule.GetType().Name} reacts to {types.Length} types of timer. List all its timers in one."),
        };
    }
}

/// <inheritdoc/>
internal sealed class RuleTimers<TTimer> : RuleTimers
    where TTimer : struct, Enum
{
    private readonly TTimer[] _timers = Enum.GetValues<TTimer>();
    private readonly string[] _names = Enum.GetNames<TTimer>();

    public override IReadOnlyList<string> Names => _names;

    public string? NameOf(TTimer timer)
    {
        int index = Array.IndexOf(_timers, timer);
        return index < 0 ? null : _names[index];
    }

    public override void Tell(Rule rule, RuleContext context, int index, int times) =>
        ((IReactToTimer<TTimer>)rule).ReactToTimer(context, _timers[index], times);
}
