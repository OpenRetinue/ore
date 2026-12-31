// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Collections.Immutable;
using Ore.Content;
using Ore.Simulation;
using Ore.Simulation.State;

namespace Ore.Narrative.Triggers;

/// <summary>What a world keeps to find the uses of its triggers. All of it follows from the state, so it is read again after a load.</summary>
[NoAllocation]
internal sealed class WorldTriggers
{
    private readonly List<int> _toLook = [];
    private readonly List<int> _toSave = [];
    private bool[] _isToSave = [];
    private EntityId[] _uses = [];
    private long[] _lookedAt = [];
    private long _tick = -1;
    private int _looks;

    /// <summary>Whether <see cref="LevelTriggers.Begin"/> was called for this world.</summary>
    public bool HasBegun { get; set; }

    /// <summary>What a save has of triggers that have not begun yet in this world.</summary>
    public Dictionary<DefinitionId, SavedTrigger> Saved { get; } = [];

    /// <summary>What the last save had, by the places of the triggers. Those of <see cref="ToSave"/> may have changed since.</summary>
    public ImmutableSortedDictionary<int, SavedTrigger> LastSaved { get; set; } = ImmutableSortedDictionary<int, SavedTrigger>.Empty;

    /// <summary>The places of the triggers that the next save asks, each once.</summary>
    public IReadOnlyList<int> ToSave => _toSave;

    /// <summary>For whoever is found inside a volume.</summary>
    public List<EntityId> Found { get; } = [];

    /// <summary>The first of those who leave volumes at once, or the default between two landings.</summary>
    public EntityId FirstToLeave { get; set; }

    /// <summary>For the signals that wait.</summary>
    public List<WaitingSignal> Waiting { get; } = [];

    /// <summary>The places among all of those that look once everybody has crossed in a step: new ones, and those whose volume everybody seems to have left.
    /// One can be in it twice.</summary>
    public List<int> ToLook => _toLook;

    public static WorldTriggers Of(WorldView world, TriggerIndex index)
    {
        WorldTriggers kept = world.PerWorld<WorldTriggers>();
        if (kept._uses.Length != index.All.Length)
        {
            kept.Read(world, index);
        }
        return kept;
    }

    /// <summary>The rule of a trigger, or the default if the world does not have it.</summary>
    public EntityId UseOf(TriggerPlan plan) => _uses[plan.Place];

    public void Add(TriggerPlan plan, EntityId use) => _uses[plan.Place] = use;

    public void LookLater(TriggerPlan plan) => _toLook.Add(plan.Place);

    /// <summary>What a save has of a trigger may have changed.</summary>
    public void SaveLater(TriggerPlan plan)
    {
        if (!_isToSave[plan.Place] && !plan.Trigger.ResetsOnLoad)
        {
            _isToSave[plan.Place] = true;
            _toSave.Add(plan.Place);
        }
    }

    /// <summary>Begins to note anew what the next save asks.</summary>
    public void ForgetToSave()
    {
        foreach (int place in _toSave)
        {
            _isToSave[place] = false;
        }
        _toSave.Clear();
    }

    public void NoteLook(TriggerPlan plan, long tick)
    {
        _looks = _tick == tick ? _looks : 0;
        _tick = tick;
        if (_lookedAt[plan.Place] != tick)
        {
            _lookedAt[plan.Place] = tick;
            _looks++;
        }
    }

    public int CountLooks(long tick) => _tick == tick ? _looks : 0;

    // Once for each world.
    [IgnoreAllocation]
    private void Read(WorldView world, TriggerIndex index)
    {
        _uses = new EntityId[index.All.Length];
        _lookedAt = new long[index.All.Length];
        _isToSave = new bool[index.All.Length];
        Array.Fill(_lookedAt, -1);
        List<EntityId> rules = [];
        world.FindRules<RunTrigger>(rules);
        foreach (EntityId rule in rules)
        {
            if (world.GetOwner(rule) != world.Entity && index.Get(((RunTrigger)world.GetParameters(rule)).Trigger) is { } plan)
            {
                Add(plan, rule);
                if (!world.TryGetState(rule, out TriggerMemory memory) || memory.SeemsLeft || !memory.HasBegun)
                {
                    LookLater(plan);
                }
                SaveLater(plan);
            }
        }
    }
}
