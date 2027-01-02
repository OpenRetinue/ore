// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.RegularExpressions;

namespace Ore.Architecture.Tests;

/// <summary>Whether something lasts beyond a visit to a region and a load is easily forgotten, and then shows only when a player comes back. So every
/// state and rule of the engine either says that it lasts or is listed here.</summary>
[TestClass]
public sealed partial class LastingAnswersTests
{
    // Where somebody is, whom they know and what they are about to do. A record says the name, the definition and the slots of a thing by itself, and what
    // the regions keep is a part of a save of its own.
    private static readonly HashSet<string> PassingStates =
    [
        "abilities:begun",
        "abilities:chained",
        "abilities:is-last-use",
        "abilities:is-let-go",
        "abilities:made-by",
        "abilities:passed",
        "ai:gathered",
        "ai:group-sightings",
        "ai:known-by",
        "ai:known-rows",
        "ai:threat-halves-in",
        "ai:waits-to-alarm",
        "ai:waits-to-be-put",
        "ai:waits-to-decide",
        "ai:waits-to-find-pack",
        "ai:waits-to-look",
        "entities:definition",
        "entities:maker",
        "growth:harmed-by",
        "narrative:scene-gifts",
        "narrative:shown-steps",
        "narrative:stage-entries",
        "ore:ability",
        "ore:aloft",
        "ore:approach",
        "ore:asleep",
        "ore:attached-by",
        "ore:away",
        "ore:beats-from:",
        "ore:beside-ground",
        "ore:body",
        "ore:bounding-radius",
        "ore:carried-to",
        "ore:cell",
        "ore:claim-value:",
        "ore:condition:",
        "ore:deck-of-platform",
        "ore:duration",
        "ore:ended",
        "ore:entered-asleep",
        "ore:face",
        "ore:facing",
        "ore:fell-at:",
        "ore:fling",
        "ore:formation",
        "ore:formation-facing",
        "ore:box-on-deck",
        "ore:free-of",
        "ore:gather",
        "ore:given-by",
        "ore:ground",
        "ore:ground-changes",
        "ore:group",
        "ore:hitbox",
        "ore:idle",
        "ore:inside",
        "ore:jump",
        "ore:keep-place",
        "ore:keep-place-searches",
        "ore:keeps-bonds",
        "ore:kept-goals",
        "ore:last-hand",
        "ore:lasting",
        "ore:lifetime",
        "ore:lost-claim",
        "ore:missed-ends",
        "ore:move-to",
        "ore:name",
        "ore:never-awake",
        "ore:on-the-way",
        "ore:order",
        "ore:place",
        "ore:place-on-deck",
        "ore:platform-step",
        "ore:priority",
        "ore:projectile",
        "ore:push-seconds",
        "ore:rule",
        "ore:slots",
        "ore:source",
        "ore:stays-in-volumes",
        "ore:steer",
        "ore:step",
        "ore:strength",
        "ore:struck",
        "ore:timers",
        "ore:velocity",
        "ore:velocity-at-arrival",
        "ore:volume",
        "ore:walk",
        "ore:walk-around-movable",
        "ore:walk-checks",
        "ore:walk-corners",
        "ore:walk-ground",
        "ore:walk-leads-off-deck",
        "ore:walk-shared-search",
        "ore:walk-waits",
        "ore:went-down",
        "ore:while-awake",
        "ore:world",
        "ragdolls:falling",
        "regions:asked",
        "regions:asleep",
        "regions:changed",
        "regions:departure",
        "regions:fights",
        "regions:followed",
        "regions:freed",
        "regions:gone",
        "regions:in",
        "regions:left",
        "regions:loaded",
        "regions:lost",
        "regions:places",
        "regions:source",
    ];

    // Rules that content or a game gives each time, and rules of what goes on now. What is left of them is in a state that lasts, or is nothing.
    private static readonly HashSet<string> PassingRules =
    [
        "AbilityActionRule",
        "AbilityLastsRule",
        "AbilityMadeRule",
        "AbilityShotRule",
        "AbsorbsRule",
        "ActiveStatusRule",
        "AffectsRule",
        "AloftRule",
        "AnimateRule",
        "ApproachRule",
        "ApproachStyleRule",
        "AttributeChangeRule",
        "AwaitsRule",
        "AwarenessOfAllRule",
        "BlocksRule",
        "BrainRule",
        "CallsForHelpRule",
        "CallsOfAllRule",
        "ChainRule",
        "ChangeAbilitiesRule",
        "ChangesThreatRule",
        "ComesLaterRule",
        "ControlledRule",
        "ConversationRule",
        "CycleRule",
        "DeathEffectRule",
        "DelayedRule",
        "DeflectsRule",
        "GuardedRule",
        "DormantRule",
        "DrawStockRule",
        "DropLootRule",
        "DropRule",
        "EarnExperienceRule",
        "EndCooldownsRule",
        "EndSceneRule",
        "ExitRule",
        "ExploresRule",
        "FaceRule",
        "FacesEnemyRule",
        "FeelsMoodRule",
        "FeelsThreatRule",
        "FillRule",
        "FlingRule",
        "ForcedTargetRule",
        "FormationRule",
        "GatherRule",
        "GuardRule",
        "GuardSummonerRule",
        "GuardThingRule",
        "HandOverRule",
        "HarmBonusRule",
        "HarmOverTimeRule",
        "HealOverTimeRule",
        "HeldRule",
        "HiddenRule",
        "HoldAgainRule",
        "HoldAtStartRule",
        "HoldRule",
        "HoverRule",
        "IgnoredRule",
        "InSceneRule",
        "LimpRule",
        "RagdollRule",
        "InStanceRule",
        "InvestigatesRule",
        "InvulnerableRule",
        "JumpRule",
        "JumpRecoveryRule",
        "JumpToRule",
        "KeepClockRule",
        "KeepExploringRule",
        "KeepPlaceRule",
        "KeepQuestsRule",
        "KeepTriggersRule",
        "KeepsAwakeRule",
        "KeepsSetRule",
        "KnownAbilitiesRule",
        "KnownOthersRule",
        "KnowsStarterRule",
        "LeavingRule",
        "LeftBehindRule",
        "LetFallRule",
        "LevelGroundRule",
        "LiftRule",
        "MadeItemRule",
        "MakeItemRule",
        "MechanismRule",
        "MemberRule",
        "MoodsOfAllRule",
        "MoveToRule",
        "OccupiedRule",
        "OffersStancesRule",
        "OnLevelRule",
        "PickUpRule",
        "PlacedCueRule",
        "PlatformRule",
        "PlaySceneRule",
        "PushRule",
        "RemoveRule",
        "ReplacesNextUseRule",
        "RideRule",
        "RosterLimitsRule",
        "RunSceneRule",
        "SceneLineRule",
        "SceneStageRule",
        "ShareExperienceRule",
        "SharesHarmRule",
        "SharedAwarenessRule",
        "ShotReactionRule",
        "ShowRule",
        "ShownApartRule",
        "SightRule",
        "SignalOnSightRule",
        "SlowTimeRule",
        "SpawnLossRule",
        "SpawnRule",
        "SpawnedDeathRule",
        "SpawnedRule",
        "SpillsRule",
        "SpreadingAreaRule",
        "StagedPropRule",
        "StagedPropScaleRule",
        "StagedShotRule",
        "StagedUseRule",
        "StandsForRule",
        "SteerRule",
        "StoreRule",
        "SwitchingSetRule",
        "TakesPartRule",
        "TargetBonusRule",
        "TelegraphedRule",
        "TransientRule",
        "ThreatBonusRule",
        "TurnToRule",
        "UsableRule",
        "UseAbilityRule",
        "UseRule",
        "WaitRule",
        "WalkRule",
        "WeaponHarmRule",
        "WeaponNumberBonusRule",
    ];

    [GeneratedRegex("""(?:\.Add(?:State|StateUnchecked|SlotState|List|Flag)|\bAddTurns)(?:<[^>(]*>)?\(\s*(?:\$?"(?:\{(\w+)\})?([^"{]*)|([A-Z]\w*)(?:\.Name)?\s*[,)])""")]
    private static partial Regex DeclaredState();

    [GeneratedRegex("""\bclass (\w+)|const string (\w+) = "([^"]+)";""")]
    private static partial Regex ClassOrConstant();

    [GeneratedRegex("""\b(abstract )?(?:partial )?class (\w+Rule)\b(?!<TParameters)""")]
    private static partial Regex RuleClass();

    [TestMethod]
    public void EveryStateOfTheEngineSaysWhetherItLasts()
    {
        string[] texts = ReadSources();
        Dictionary<string, string> constants = [];
        foreach (string text in texts)
        {
            string? current = null;
            foreach (Match match in ClassOrConstant().Matches(text))
            {
                current = match.Groups[1].Success ? match.Groups[1].Value : current;
                if (match.Groups[3].Success)
                {
                    constants[match.Groups[2].Value == "Name" ? current! : match.Groups[2].Value] = match.Groups[3].Value;
                }
            }
        }
        Dictionary<string, bool> states = [];
        foreach (string text in texts)
        {
            foreach (Match match in DeclaredState().Matches(text))
            {
                // What is no constant is another method, or a declaration that takes its name from its caller.
                string constant = match.Groups[1].Value + match.Groups[3].Value;
                string? name = constant.Length == 0 ? match.Groups[2].Value : constants.GetValueOrDefault(constant);
                if (name is null)
                {
                    continue;
                }
                states[name] = CallAt(text, match.Index).Contains("isLasting: true", StringComparison.Ordinal);
            }
        }

        Assert.IsGreaterThan(60, states.Count, "The scan finds the states of the engine.");
        CheckAnswers(states, PassingStates);
    }

    [TestMethod]
    public void EveryRuleOfTheEngineSaysWhetherItLasts()
    {
        Dictionary<string, bool> rules = [];
        foreach (string text in ReadSources())
        {
            MatchCollection classes = ClassOrConstant().Matches(text);
            foreach (Match match in RuleClass().Matches(text).Where(match => !match.Groups[1].Success))
            {
                int end = classes.FirstOrDefault(next => next.Groups[1].Success && next.Index > match.Index + match.Length)?.Index ?? text.Length;
                rules[match.Groups[2].Value] = text[match.Index..end].Contains(" override bool IsLasting(", StringComparison.Ordinal);
            }
        }

        Assert.IsGreaterThan(50, rules.Count, "The scan finds the rules of the engine.");
        CheckAnswers(rules, PassingRules);
    }

    private static void CheckAnswers(Dictionary<string, bool> found, HashSet<string> passing)
    {
        string[] silent = [.. found.Where(kind => !kind.Value && !passing.Contains(kind.Key)).Select(kind => kind.Key).Order(StringComparer.Ordinal)];
        string[] wrong = [.. passing.Where(name => !found.TryGetValue(name, out bool lasts) || lasts).Order(StringComparer.Ordinal)];
        Assert.IsEmpty(silent, $"These neither say that they last nor are listed here as passing: {string.Join(", ", silent)}");
        Assert.IsEmpty(wrong, $"These are listed here as passing, and last or are gone: {string.Join(", ", wrong)}");
    }

    private static string CallAt(string text, int start)
    {
        int depth = 0;
        for (int index = text.IndexOf('(', start); index < text.Length; index++)
        {
            depth += text[index] switch { '(' => 1, ')' => -1, _ => 0 };
            if (depth == 0)
            {
                return text[start..index];
            }
        }
        return text[start..];
    }

    private static string[] ReadSources() =>
        [.. Directory.EnumerateFiles(Path.Combine(RefusalKindsPageTests.FindRoot(), "src"), "*.cs", SearchOption.AllDirectories)
            .Where(file => !file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Select(File.ReadAllText)];
}
