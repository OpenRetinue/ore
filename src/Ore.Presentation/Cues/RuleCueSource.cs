// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Presentation.Cues;

/// <summary>The rules that somebody has and that are awake, by the name that content knows them by, as <c>rule:stun</c>.</summary>
public sealed class RuleCueSource : ICueSource
{
    private readonly Dictionary<string, string> _keys = new(StringComparer.Ordinal);
    private readonly List<EntityId> _rules = [];

    /// <inheritdoc />
    public ChangeAspect? GetAspect(WorldView view)
    {
        ArgumentNullException.ThrowIfNull(view);
        return view.ChangeAspects.Rules;
    }

    /// <inheritdoc />
    public void Collect(WorldView view, EntityId who, List<string> names)
    {
        ArgumentNullException.ThrowIfNull(view);
        _rules.Clear();
        view.FindRules(who, _rules);
        foreach (EntityId rule in _rules)
        {
            if (!view.IsAwake(rule))
            {
                continue;
            }
            string name = view.GetRuleName(rule);
            if (!_keys.TryGetValue(name, out string? key))
            {
                _keys[name] = key = "rule:" + name;
            }
            names.Add(key);
        }
    }
}
