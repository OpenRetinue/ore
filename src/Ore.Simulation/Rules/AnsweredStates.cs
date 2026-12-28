// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <summary>States that rules gave themselves in their answers, until the operation is applied.</summary>
internal abstract class AnsweredStates
{
    public abstract void RemoveLast();

    /// <summary>Gives the rules their states, and forgets them here.</summary>
    public abstract void ApplyTo(RuleRunner runner);
}

/// <inheritdoc/>
internal sealed class AnsweredStates<TState>(StateKind<TState> kind) : AnsweredStates
    where TState : struct
{
    private readonly List<(EntityId Use, TState State)> _states = [];

    public void Add(EntityId use, in TState state) => _states.Add((use, state));

    public bool TryGet(EntityId use, out TState state)
    {
        for (int index = _states.Count - 1; index >= 0; index--)
        {
            if (_states[index].Use == use)
            {
                state = _states[index].State;
                return true;
            }
        }
        state = default;
        return false;
    }

    public override void RemoveLast() => _states.RemoveAt(_states.Count - 1);

    public override void ApplyTo(RuleRunner runner)
    {
        foreach ((EntityId use, TState state) in _states)
        {
            runner.Store.Set(use, kind, state);
            runner.NoteChangeOfRule(use);
        }
        _states.Clear();
    }
}
