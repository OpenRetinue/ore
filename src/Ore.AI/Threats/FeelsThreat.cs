// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Content.Formulas;
using Ore.Simulation.Combat;
using Ore.Simulation.Facts;
using Ore.Simulation.Rules;

namespace Ore.AI.Threats;

/// <summary>How much of a threat others become to its owner by what they do, and how fast that fades. Content calls it <c>ai:threat</c>, which
/// <see cref="ThreatRules.AddThreat"/> adds.</summary>
public sealed record FeelsThreat : RuleParameters
{
    /// <summary>The threat by the kind of what was done, such as <see cref="NoticedBy.Harm"/>. The formulas read <c>amount</c>, the owner without a role
    /// and the <c>source</c>, that of <see cref="NoticedBy.Healing"/> also the <see cref="Healed"/>, and less than 0 counts as 0. A kind that is not here takes the threat of
    /// <see cref="AwarenessOptions.GetThreat"/>, and so does a healing for an <see cref="ThreatMade.IsOnlooker"/>.</summary>
    public IReadOnlyDictionary<DefinitionId, Formula> Kinds { get; init; } = new Dictionary<DefinitionId, Formula>();

    /// <summary>The seconds in which a threat halves, or null for <see cref="AwarenessOptions.ThreatHalvesIn"/>.</summary>
    public float? HalvesIn { get; init; }

    /// <summary>The role of whoever was healed.</summary>
    public const string Healed = "healed";
}

internal sealed class FeelsThreatRule(FactNames names, Awareness awareness) : Rule<FeelsThreat>, IReactTo<Attached>, IReactTo<FellAsleep>, IReactTo<Awoke>, IReactTo<Ended>
{
    internal static readonly StackId Stack = new("ai:threat");

    private static readonly Refusal FeelsAlready = new("they feel threats like that already") { Kind = new("ore:same-as-present") };

    private readonly FactNames _names = names;
    private readonly Awareness _awareness = awareness;

    protected override StackId? GetStack(FeelsThreat parameters) => Stack;

    protected override StackAnswer Meet(PresentRule present, in ArrivingRule<FeelsThreat> arriving) =>
        present.Parameters == arriving.Parameters ? StackAnswer.KeepPresent(FeelsAlready) : StackAnswer.Replace;

    protected override string? FindFault(FeelsThreat parameters)
    {
        if (parameters.HalvesIn is { } seconds && !(seconds > 0 && float.IsFinite(seconds)))
        {
            return Fault(seconds);
        }
        foreach ((DefinitionId kind, Formula formula) in parameters.Kinds)
        {
            if (_names.RolesIn(formula).Any(static role => role is not (FactNames.Owner or CombatRules.Source or FeelsThreat.Healed or ThreatAmount.Role))
                || (kind != NoticedBy.Healing && _names.RolesIn(formula).Contains(FeelsThreat.Healed)))
            {
                return Fault(kind);
            }
        }
        return NoticedBy.FindFault(parameters.Kinds.Keys);
    }

    // Texts only for a fault in the content.
    [IgnoreAllocation]
    private static string Fault(float seconds) => $"no threat halves in {seconds} s";

    [IgnoreAllocation]
    private static string Fault(DefinitionId kind) =>
        $"the formula of '{kind}' reads a role that is not there: there are only the owner, without a role, the '{CombatRules.Source}' and, for '{NoticedBy.Healing}', the '{FeelsThreat.Healed}'";

    public void React(RuleContext rule, in Attached happened) => _awareness.UpdateThreatRate(rule);

    public void React(RuleContext rule, in FellAsleep happened) => UpdateIfConditionChanged(rule, happened.Reasons);

    public void React(RuleContext rule, in Awoke happened) => UpdateIfConditionChanged(rule, happened.Reasons);

    private void UpdateIfConditionChanged(RuleContext rule, SleepReasons reasons)
    {
        if ((reasons & SleepReasons.NeedFails) != SleepReasons.None)
        {
            _awareness.UpdateThreatRate(rule);
        }
    }

    public void React(RuleContext rule, in Ended happened) => _awareness.UpdateThreatRate(rule);
}
