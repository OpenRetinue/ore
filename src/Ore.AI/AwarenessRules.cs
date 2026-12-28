// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.AI.Remembering;
using Ore.AI.Threats;
using Ore.Simulation.Rules;
using Ore.Simulation.Spawning;
using Ore.Simulation.State;
using Ore.Simulation.Triggers;

namespace Ore.AI;

/// <summary>Adds awareness to the rules of a game.</summary>
public static class AwarenessRules
{
    /// <summary>Declares that actors can notice and remember others, with the rule <see cref="Sight"/>, what each knows in a list of their own and, for
    /// groups, <see cref="SharedAwareness"/>. There is one such declaration.</summary>
    /// <exception cref="ArgumentException">It is declared already, the time in which a threat halves is not above 0, the distance of a near miss is
    /// negative or not finite, or nobody may know anybody.</exception>
    public static Awareness AddAwareness(this RuleSchemaBuilder rules, AwarenessOptions options)
    {
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(options);
        if (!(options.ThreatHalvesIn > 0))
        {
            throw new ArgumentException($"A threat cannot halve in {options.ThreatHalvesIn} s.", nameof(options));
        }
        if (!(options.NearMissMeters >= 0 && float.IsFinite(options.NearMissMeters)))
        {
            throw new ArgumentException($"Nothing can miss by {options.NearMissMeters} m.", nameof(options));
        }
        if (options.MostAlarmed < 0)
        {
            throw new ArgumentException($"Nobody can alarm {options.MostAlarmed} others.", nameof(options));
        }
        if (options.MostKnown < 1)
        {
            throw new ArgumentException($"Nobody can know at most {options.MostKnown} others.", nameof(options));
        }
        TellOperation<Looked> look = new(static looked => looked.Observer);
        rules.AddOperation("ai:look", look);
        ListKind<KnownRow> rows = rules.States.AddList("ai:known-rows", 1, AwarenessForms.Default.KnownRow);
        ListKind<WeakId> knownBy = rules.States.AddList("ai:known-by", 1, AwarenessForms.Default.WeakId);
        StateKind<float> halvesIn = rules.States.AddState("ai:threat-halves-in", 1, AwarenessForms.Default.Single);
        ThreatValue threats = new(options);
        ListKind<GroupSighting> sightings = rules.States.AddList("ai:group-sightings", 1, AwarenessForms.Default.GroupSighting);
        GroupMemory memory = new(options, sightings);
        ShareOperation share = new(options, memory, sightings, rows);
        rules.AddOperation("ai:share", share);
        ListKind<Gathered> gathered = rules.States.AddList("ai:gathered", 1, AwarenessForms.Default.Gathered);
        GatherOperation gather = new(gathered);
        rules.AddOperation("ai:gather", gather);
        RememberOperation remember = new(options, threats, memory, rows, knownBy, halvesIn);
        rules.AddOperation("ai:remember", remember);
        ForgetDeadOperation forgetDead = new(rows);
        rules.AddOperation("ai:forget-dead", forgetDead);
        Awareness awareness = new(options, threats, remember, rows, knownBy, halvesIn, gathered, gather);
        rules.AddRule("ai:sight", 1, new SightRule(options, look, awareness, memory, rules.AddTurns("ai:waits-to-look"), rules.AddTurns("ai:waits-to-alarm")));
        rules.AddRule("ai:known", 1, new KnownOthersRule(awareness, remember, share, rows));
        rules.AddRule("ai:awareness", 1, new AwarenessOfAllRule(awareness, remember, forgetDead, knownBy));
        rules.AddRule("ai:shared-awareness", 1, new SharedAwarenessRule(options, awareness, memory, share));
        return awareness;
    }

    /// <summary>Declares the rule <see cref="SignalOnSight"/>.</summary>
    /// <param name="rules">The rules of the game.</param>
    /// <param name="signals">What <see cref="SignalRules.AddSignals"/> has given.</param>
    /// <exception cref="ArgumentException">It is declared already.</exception>
    public static void AddSignalOnSight(this RuleSchemaBuilder rules, TellOperation<Signal> signals)
    {
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(signals);
        rules.AddRule("ai:signal-on-sight", 1, new SignalOnSightRule(signals));
    }

    /// <summary>Declares the rule <see cref="KnowsStarter"/>.</summary>
    /// <param name="rules">The rules of the game, which have <see cref="AddAwareness"/>.</param>
    /// <param name="spawners">What <see cref="SpawnerRules.AddSpawners"/> has given.</param>
    /// <param name="awareness">What <see cref="AddAwareness"/> has given.</param>
    /// <exception cref="ArgumentException">It is declared already.</exception>
    public static void AddKnowsStarter(this RuleSchemaBuilder rules, Spawners spawners, Awareness awareness)
    {
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(spawners);
        ArgumentNullException.ThrowIfNull(awareness);
        rules.AddRule("ai:knows-starter", 1, new KnowsStarterRule(spawners, awareness));
    }
}
