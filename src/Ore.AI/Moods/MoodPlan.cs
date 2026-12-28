// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.AI.Targets;
using Ore.Content;
using Ore.Content.Formulas;
using Ore.Simulation;
using Ore.Simulation.Abilities;
using Ore.Simulation.Combat;
using Ore.Simulation.Commands;
using Ore.Simulation.Facts;
using Ore.Simulation.Rules;
using Ore.Simulation.State;
using Ore.Simulation.Statuses;

namespace Ore.AI.Moods;

/// <summary>A mood with all that its rule needs made once.</summary>
internal sealed class MoodPlan : IActionGiver
{
    /// <summary>The role of whoever feels it, in what a stage does and for functions of two, such as the distance to a friend.</summary>
    public const string User = "user";

    /// <summary>The role of the one of the group to whom something has happened.</summary>
    public const string Friend = "friend";

    internal static readonly string HarmRole = ((ILentRole)new AnsweredHarm(0, 0, 0, 1)).Role;

    private const string NoFriend = $"Only 'friendDied' and 'friendMood' have a '{Friend}' to read.";

    // They need whom the actor follows, or a place around the other, which a mood does not look for.
    private static readonly string[] NotRead = ["attacked_by_leader", "threat_to_leader", "attack_room"];

    private readonly FactNames _names;

    public MoodPlan(MoodDefinition mood, FactNames names, GameCommands commands)
    {
        (Definition, _names, Stack) = (mood, names, new StackId($"ai:mood:{mood.Id}"));
        Stages = [.. mood.Stages.Select(stage => new Stage(
            stage.At, stage.Until, stage.Status is { } status ? new ActiveStatus(status) : null, [.. stage.Do.Select(action => new PlannedAction(action, names, commands, levels: null))]))];
        Rises = [.. mood.RaisedBy.Select(rise => new Rise(rise, rise.Status is { } status ? new ActiveStatus(status) : null, FormulasOf(rise).Any(static one => one.Roles.Contains(Friend))))];
        ReadsHarm = mood.RaisedBy.Any(rise => FormulasOf(rise).Any(one => one.Roles.Contains(HarmRole)));
    }

    public readonly record struct Stage(Formula At, Formula? Until, ActiveStatus? Status, PlannedAction[] Do);

    public readonly record struct Rise(MoodRise Of, ActiveStatus? Status, bool ReadsFriend);

    public MoodDefinition Definition { get; }

    public StackId Stack { get; }

    public Stage[] Stages { get; }

    public Rise[] Rises { get; }

    /// <summary>Whether a formula reads the harm that was done.</summary>
    public bool ReadsHarm { get; }

    /// <summary>Whether a stage of it raises a mood of a friend.</summary>
    public bool IsToldToFriends { get; init; }

    /// <summary>Whether a death in the group raises it.</summary>
    public bool FollowsDeaths { get; init; }

    /// <summary>Whether something that happens to a friend raises it.</summary>
    public bool IsRaisedBy(MoodEvent on, DefinitionId mood)
    {
        foreach (Rise rise in Rises)
        {
            if (rise.Of.On == on && (on != MoodEvent.FriendMood || rise.Of.Mood!.Definition.Id == mood))
            {
                return true;
            }
        }
        return false;
    }

    public void Follow<TOutcome>(Request<TOutcome> request)
        where TOutcome : struct => request.IfRefused(this, static (rule, why, plan) => plan.Report(rule, why));

    public void FollowRule(RuleContext rule, in Attach attach) => rule.Attach(attach, out _).IfRefused(this, static (rule, why, plan) => plan.Report(rule, why));

    // Made when something that a mood does is refused.
    [IgnoreAllocation]
    public void Report(RuleContext rule, Refusal why)
    {
        string message = $"Something that the mood '{Definition.Id}' does was refused: {why.Reason}.";
        if (why.IsMistake)
        {
            rule.ReportError(message);
        }
        else
        {
            rule.Inform(message);
        }
    }

    public IEnumerable<DefinitionFault> FindFaults()
    {
        MoodDefinition mood = Definition;
        if (!(mood.Most > 0 && double.IsFinite(mood.Most)))
        {
            yield return new("$.most", "The highest level is above 0, and finite.");
        }
        if (mood.Diminishes is { } diminishes && !(diminishes.Factor is >= 0 and <= 1 && diminishes.Seconds is null or > 0))
        {
            yield return new("$.diminishes", "'factor' is from 0 to 1, and 'seconds' above 0.");
        }
        if (mood.PerSecond is { } perSecond && ((_names.RolesIn(perSecond).Contains(Friend) ? NoFriend : null) ?? FindFault(_names.RolesIn(perSecond), perSecond, hasSource: true, hasHarm: false)) is { } wrong)
        {
            yield return new("$.perSecond", wrong);
        }
        for (int index = 0; index < mood.RaisedBy.Count; index++)
        {
            foreach (DefinitionFault fault in FindFaults(mood.RaisedBy[index], $"$.raisedBy[{index}]"))
            {
                yield return fault;
            }
        }
        if (mood.Stages.Count == 0)
        {
            yield return new("$.stages", "A mood without a stage does nothing.");
        }
        for (int index = 0; index < mood.Stages.Count; index++)
        {
            foreach (DefinitionFault fault in FindFaults(index, $"$.stages[{index}]"))
            {
                yield return fault;
            }
        }
    }

    private IEnumerable<DefinitionFault> FindFaults(MoodRise rise, string path)
    {
        if (rise.Add is null == rise.To is null)
        {
            yield return new(path, "An event has either 'add' or 'to'.");
        }
        if (rise.Kinds is not null && (rise.On != MoodEvent.Threat ? "'kinds' counts only for 'threat'." : NoticedBy.FindFault(rise.Kinds)) is { } kinds)
        {
            yield return new($"{path}.kinds", kinds);
        }
        bool hasFriend = rise.On is MoodEvent.FriendDied or MoodEvent.FriendMood;
        if (rise.On == MoodEvent.FriendMood == rise.Mood is null)
        {
            yield return new($"{path}.mood", rise.Mood is null ? "'friendMood' needs the 'mood' of the friend." : "'mood' counts only for 'friendMood'.");
        }
        if (rise.Who != MoodFriend.Any && !hasFriend)
        {
            yield return new($"{path}.who", "'who' counts only for 'friendDied' and 'friendMood'.");
        }
        if (rise.DiminishesBy is { } factor && (Definition.Diminishes is null ? "It counts only for a mood with 'diminishes'." : factor is >= 0 and <= 1 ? null : "It is from 0 to 1.") is { } wrong)
        {
            yield return new($"{path}.diminishesBy", wrong);
        }
        foreach ((string name, IReadOnlySet<string> roles, Formula? formula, Condition? condition) in FormulasOf(rise))
        {
            bool hasHarm = rise.On == MoodEvent.Harmed;
            if (!hasFriend && roles.Contains(Friend))
            {
                yield return new($"{path}.{name}", NoFriend);
            }
            else if ((formula is not null ? FindFault(roles, formula, hasSource: true, hasHarm) : FindFault(roles, condition!, hasHarm)) is { } fault)
            {
                yield return new($"{path}.{name}", fault);
            }
        }
    }

    private IEnumerable<DefinitionFault> FindFaults(int index, string path)
    {
        MoodStage stage = Definition.Stages[index];
        if (FindFault(_names.RolesIn(stage.At), stage.At, hasSource: false, hasHarm: false) is { } at)
        {
            yield return new($"{path}.at", at);
        }
        else if (Constant(stage.At) is { } limit && (!(limit > 0) || (index > 0 && limit <= Constant(Definition.Stages[index - 1].At))))
        {
            yield return new($"{path}.at", "It is above 0, and above that of the stage before.");
        }
        if (stage.Until is { } end && (FindFault(_names.RolesIn(end), end, hasSource: false, hasHarm: false)
            ?? (Constant(end) < 0 || Constant(end) >= Constant(stage.At) ? "It is 0 or more, and below 'at'." : null)) is { } until)
        {
            yield return new($"{path}.until", until);
        }
        if (stage.Status is null && stage.Do.Count == 0)
        {
            yield return new(path, "A stage has a 'status', 'do' or both.");
        }
        for (int action = 0; action < stage.Do.Count; action++)
        {
            PlannedAction planned = Stages[index].Do[action];
            if ((planned.FindFault() ?? (planned.Roles.FirstOrDefault(static role => role is not (User or CombatRules.Source)) is { } role
                ? $"There is no '{role}' here, only the '{User}' and the '{CombatRules.Source}'." : null)) is { } fault)
            {
                yield return new($"{path}.do[{action}]", fault);
            }
        }
    }

    private static float? Constant(Formula formula) => formula.IsConstant ? formula.Evaluate(null) : null;

    private IEnumerable<(string Name, IReadOnlySet<string> Roles, Formula? Formula, Condition? Condition)> FormulasOf(MoodRise rise)
    {
        if (rise.Add is { } add)
        {
            yield return ("add", _names.RolesIn(add), add, null);
        }
        if (rise.To is { } to)
        {
            yield return ("to", _names.RolesIn(to), to, null);
        }
        if (rise.If is { } condition)
        {
            yield return ("if", _names.RolesIn(condition), null, condition);
        }
    }

    private string? FindFault(IReadOnlySet<string> roles, Formula formula, bool hasSource, bool hasHarm) =>
        FindFault(roles, hasSource, hasHarm, _names.NamesRole(formula, CombatRules.Target), name => _names.ReadsOfActor(formula, name));

    private string? FindFault(IReadOnlySet<string> roles, Condition condition, bool hasHarm) =>
        FindFault(roles, hasSource: true, hasHarm, _names.NamesRole(condition, CombatRules.Target), name => _names.ReadsOfActor(condition, name));

    // Names of two, such as the distance, read a target too, which is the owner.
    private static string? FindFault(IReadOnlySet<string> roles, bool hasSource, bool hasHarm, bool namesTarget, Func<string, bool> reads) =>
        Array.Find(NotRead, name => reads(name)) is { } name ? $"A mood cannot read '{name}'."
        : !hasHarm && roles.Contains(HarmRole) ? "Only 'harmed' has a harm to read."
        : !hasSource && roles.Any(static role => role != FactNames.Owner) ? "A limit reads only the owner, without a role."
        : namesTarget || roles.Any(static role => role is not (FactNames.Owner or CombatRules.Source or CombatRules.Target or EnemyNames.Role or Friend or User) && role != HarmRole)
            ? $"It reads a role that is not there: there are only the owner, without a role, and the '{CombatRules.Source}'."
        : null;
}
