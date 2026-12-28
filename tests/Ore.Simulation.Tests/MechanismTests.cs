// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Reflection;
using System.Reflection.Emit;
using Ore.Simulation.Rules;

namespace Ore.Simulation.Tests;

/// <summary>Keeps the mechanisms on top of the kernel of the simulation from using more of its internals, since a mechanism of a game cannot use any. It reads the compiled code.</summary>
[TestClass]
public sealed class MechanismTests
{
    private const BindingFlags Declared = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly;

    private static readonly Dictionary<short, OpCode> Codes = typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static)
        .Select(static field => (OpCode)field.GetValue(null)!).ToDictionary(static code => code.Value);

    // By folder, and one that is not here uses none. It may only get shorter: a mechanism that needs more goes through a public point, or adds one. By type: "(itself)" is an
    // internal interface that it implements or names, and a property stands for its getter and setter.
    private static readonly Dictionary<string, string[]> KnownUses = new()
    {
        ["Abilities"] =
        [
            "Actors.Life: IsDead",
            "Combat.HarmList: Add",
            "Combat.INamesHarmKind: (itself)",
            "Facts.ActorFunction: Of",
            "Facts.FactNames: AddFunction",
            "Facts.FactScope: Rebind, Rent",
            "Rules.Amount: State",
            "Rules.Refusal: Mistake",
            "Rules.RuleSchemaBuilder: HasRule",
            "State.EntityId: Value",
            "State.WeakId: Target",
            "WorldView: CheckHolds, Fall, TryFindFallGround, TryGetKind",
        ],
        ["Abilities.Bars"] =
        [
            "Rules.Refusal: Mistake",
        ],
        ["Amounts"] =
        [
            "Facts.ActorFunction: Of",
            "Facts.FactNames: AddFunction, IsTaken",
            "Facts.FactScope: Rent",
            "Rules.LoadedState: Gone",
            "Rules.Refusal: Mistake, With",
            "Rules.RuleSchemaBuilder: AddEngineRule, AddRegaining, Life",
            "State.StateSchemaBuilder: LetGo",
        ],
        ["Attributes"] =
        [
            "Facts.ActorFunction: Of",
            "Facts.ActorName: .ctor, ReadBase",
            "Facts.FactNames: AddFunction, AddName, IndexOf, IsSteady, IsSteadyFunction, IsTaken",
            "Facts.FactScope: Rank, ReadsBase, Rent, Rule",
            "Rules.IRuleGivers: (itself)",
            "Rules.ISteadyContributor: (itself)",
            "Rules.KeptValues: Get",
            "Rules.QuestionException: .ctor",
            "Rules.RuleSchemaBuilder: RuleGivers",
            "State.EntityStore.EntriesOf: GetEnumerator",
            "State.ListEntry: Value",
            "State.ListStore: Current, Dispose, MoveNext",
            "State.StateKind: ChangesValues",
            "WorldView: FindGivenRanks, Kept, ListOf, TryGetGiven",
        ],
        ["Commands"] =
        [
            "Facts.FactNames: Read",
        ],
        ["Defeats"] =
        [
            "Facts.FactScope: Rent",
            "Rules.Refusal: Mistake",
        ],
        ["Definitions"] =
        [
            "Facts.ActorFunction: Of",
            "Facts.FactDefinition: Read",
            "Facts.FactNames: AddFunction, FactOf, IsSteady, IsSteadyFunction",
            "Facts.FactScope: Rent",
            "Projectiles.Projectile: CheckLength, CheckSpeed",
            "Rules.Amount: State",
            "Rules.IItemNeeds: (itself)",
            "Rules.LoadedState: FindGiven, HasParameters",
            "Rules.NewEntity: Given",
            "Rules.Refusal: Mistake, With",
            "Rules.RuleForms: Default, DefinitionId",
            "Rules.RuleSchemaBuilder: AddEngineRule, FindFault, FindRulesOfDeath, HasItems, HasProjectiles, HasRule, HasVolumes, ItemNeeds, Life",
            "WorldView: ItemsInUse",
        ],
        ["Exploration"] =
        [
            "Rules.Refusal: Mistake",
        ],
        ["Growth"] =
        [
            "Actors.CheckedAmount: Finite, Limit, ThrowIfNegative",
            "Facts.FactScope: Rank, ReadsBase, Rent",
            "Rules.Refusal: Mistake",
        ],
        ["Hitboxes"] =
        [
            "Hitbox: GetBounds",
            "Rules.IMovingHitbox: (itself)",
            "Rules.IMovingHitboxes: (itself)",
            "Rules.RuleSchemaBuilder: MovingHitboxes",
        ],
        ["Items.Modifiers"] =
        [
            "Facts.FactNames: Read",
            "Facts.FactScope: MayLackAny, Rule",
            "Rules.Attach: GivenBy",
            "Rules.IRuleGivers: (itself), CanDecide, IsGiven, IsKnown",
            "Rules.LoadedState: FindGiven, FindRules, HasParameters",
            "Rules.NewEntity: Given",
            "Rules.OperationChanges: Remake",
            "Rules.OperationEvents: TellAttached, TellItemsChanged",
            "Rules.OperationScope: AddHolders",
            "Rules.Refusal: Mistake",
            "Rules.RuleSchemaBuilder: RuleGivers",
            "WorldView: CheckRemade, FindMadeAsIf, GetGiver",
        ],
        ["Loot"] =
        [
            "Rules.GroundRunner.FallGround: Open",
            "WorldView: Fall, TryFindFallGround",
        ],
        ["Parties"] =
        [
            "Facts.FactScope: Rent",
            "Rules.Refusal: Mistake, With",
            "Rules.RuleSchemaBuilder: Life",
        ],
        ["Regions"] =
        [
            "Actors.Life: IsDead",
            "Rules.Refusal: Mistake",
            "Rules.RuleSchemaBuilder: Life",
            "Rules.WorldEvents: Note",
            "State.EntityId: Value",
            "State.EntitySet.Pass: Current, Dispose, MoveNext",
            "State.EntityStore: Clear, Entries, Exists, Get, Has, ReplaceAll, Set, TryGet, With",
            "State.EntityStore.EntitiesWith: GetEnumerator",
            "State.EntityStore.EntriesOf: GetEnumerator",
            "State.ListEntry: Value",
            "State.ListStore: Current, Dispose, MoveNext",
            "State.WeakId: Target",
            "World: IsGone, SpatialIndexes, Store",
            "WorldView: FindPlaced",
        ],
        ["Saves"] =
        [
            "Facts.FactResets: LeaveOut",
            "RandomNumbers: .ctor, State",
            "Rules.RuleForms: Default, WorldState",
            "Rules.RuleSchema: FactResets, Operations, SaveChecks, SaveParts, SetLeaderLink",
            "Rules.SavePart: Give, Name, Take",
            "Rules.SaveScope: Resets",
            "Rules.SavedPart: Write",
            "Rules.SavedText: .ctor",
            "Rules.WorldEvents: HasWaiting",
            "Rules.WorldState: NextOrder, Random, Tick, TicksPerSecond",
            "World: .ctor, GoOnFrom, IsSettled, Schema, State, ThrowIfAnythingWaits",
        ],
        ["Setup"] =
        [
            "Facts.FactNames: .ctor, Close, FindFaults",
            "Rules.RuleSchemaBuilder: Build",
        ],
        ["Spawning"] =
        [
            "Actors.Life: IsDead",
            "Rules.Refusal: Mistake, With",
            "Rules.RuleSchemaBuilder: AddEngineRule, FindRulesOfDeath",
            "State.WeakId: Target",
            "World: SetRuleState",
        ],
        ["Stances"] =
        [
            "Facts.FactScope: Rent",
            "Rules.Refusal: Mistake",
            "Rules.RuleForms: Default, DefinitionId",
        ],
        ["Statuses"] =
        [
            "Combat.DoseRefusals: HasIt, HasStronger",
            "Combat.OverTimeState: Amount",
            "Facts.ActorFunction: Of",
            "Facts.FactNames: AddFunction",
            "Facts.FactScope: Rent, Rule",
            "Facts.GameFunction: AsSteady",
        ],
        ["Things"] =
        [
            "Rules.RuleSchemaBuilder: HasRule, HasVolumes",
            "Volumes.VolumeShape: BoxAround",
        ],
        ["Things.Affecting"] =
        [
            "Facts.FactScope: Rent",
            "Rules.Refusal: Mistake",
        ],
        ["Things.Moving"] =
        [
            "Rules.Refusal: Mistake",
        ],
        ["Things.Timing"] =
        [
            "Rules.Refusal: Mistake",
        ],
        ["Things.Using"] =
        [
            "Orders.BodyHolders: Find",
            "Rules.Refusal: Mistake",
            "State.WeakId: Target",
            "Volumes.VolumeShape: BoxAround",
        ],
        ["Trade"] =
        [
            "Facts.ActorFunction: Of",
            "Facts.FactNames: AddFunction",
            "Rules.Refusal: Mistake, With",
            "Rules.RuleForms: Default, DefinitionId",
        ],
        ["Waiting"] =
        [
            "Rules.RuleSchemaBuilder: AddEngineRule",
            "State.WeakId: Target",
        ],
    };

    [TestMethod]
    public void MechanismsUseNoFurtherInternalsOfTheKernel()
    {
        HashSet<(string Folder, string Member)> uses = FindInternalUses();
        HashSet<(string Folder, string Member)> known = [.. KnownUses.SelectMany(static folder => folder.Value.SelectMany(NamesIn).Select(member => (folder.Key, member)))];

        Assert.IsEmpty(uses.Except(known), "Every folder of Ore.Simulation that KernelFolders does not name is a mechanism, and may use only what a mechanism "
            + $"of a game can. Use a public member instead of these internals of the kernel, or add a public extension point: {Describe(uses.Except(known))}");
        Assert.IsEmpty(known.Except(uses), $"Nothing in these folders uses these any more, so take them out of KnownUses: {Describe(known.Except(uses))}");
    }

    private static IEnumerable<string> NamesIn(string line)
    {
        string type = line.Split(": ")[0];
        return line.Split(": ")[1].Split(", ").Select(member => member == "(itself)" ? type : $"{type}.{member}");
    }

    private static string Describe(IEnumerable<(string Folder, string Member)> uses) =>
        string.Join("; ", uses.GroupBy(static use => use.Folder, static use => use.Member).OrderBy(static folder => folder.Key, StringComparer.Ordinal)
            .Select(static folder => $"{string.Join(", ", folder.Order(StringComparer.Ordinal))} in {folder.Key}"));

    private static HashSet<(string Folder, string Member)> FindInternalUses()
    {
        HashSet<(string Folder, string Member)> uses = [];
        foreach (Type type in typeof(World).Assembly.GetTypes())
        {
            if (FolderOf(type) is not { } folder || IsKernel(folder))
            {
                continue;
            }
            foreach (MemberInfo used in type.GetMembers(Declared).OfType<MethodBase>().SelectMany(FindUsed).Concat(BasesOf(type)))
            {
                if (NameOf(used) is { } name)
                {
                    uses.Add((folder, name));
                }
            }
        }
        return uses;
    }

    private static IEnumerable<MemberInfo> BasesOf(Type type) => type.GetInterfaces().Concat(type.BaseType is { } parent ? [parent] : []);

    // Null for what a game can use too, and for what is not of the kernel.
    private static string? NameOf(MemberInfo used)
    {
        Type type = used as Type ?? used.DeclaringType!;
        if (type.IsGenericType)
        {
            type = type.GetGenericTypeDefinition();
        }
        if (type.Assembly != typeof(World).Assembly || FolderOf(type) is not { } folder || !IsKernel(folder) || type.Name.StartsWith('<'))
        {
            return null;
        }
        bool isOpen = type.IsVisible && used switch
        {
            MethodBase method => method.IsPublic || method.IsFamily || method.IsFamilyOrAssembly,
            FieldInfo field => field.IsPublic || field.IsFamily || field.IsFamilyOrAssembly,
            _ => true,
        };
        string typeName = type.FullName!["Ore.Simulation.".Length..].Split('`')[0].Replace('+', '.');
        string member = used.Name.StartsWith("get_", StringComparison.Ordinal) || used.Name.StartsWith("set_", StringComparison.Ordinal) ? used.Name[4..] : used.Name;
        return isOpen ? null : used is Type ? typeName : $"{typeName}.{member}";
    }

    private static bool IsKernel(string folder) => folder is "" || KernelFolders.Names.Contains(folder);

    // With the folders around it, such as Items.Modifiers, and empty for a type outside a folder.
    private static string? FolderOf(Type type) =>
        type.Namespace is "Ore.Simulation" ? "" : type.Namespace?.StartsWith("Ore.Simulation.", StringComparison.Ordinal) == true ? type.Namespace["Ore.Simulation.".Length..] : null;

    private static IEnumerable<MemberInfo> FindUsed(MethodBase method)
    {
        if (method.GetMethodBody()?.GetILAsByteArray() is not { } code)
        {
            yield break;
        }
        Type[]? ofType = method.DeclaringType!.IsGenericType ? method.DeclaringType.GetGenericArguments() : null;
        Type[]? ofMethod = method.IsGenericMethod ? method.GetGenericArguments() : null;
        for (int at = 0; at < code.Length;)
        {
            OpCode one = Codes[code[at] == 0xfe ? (short)(0xfe00 | code[at + 1]) : code[at]];
            at += one.Size;
            if (one.OperandType is OperandType.InlineMethod or OperandType.InlineField or OperandType.InlineTok or OperandType.InlineType)
            {
                yield return method.Module.ResolveMember(BitConverter.ToInt32(code, at), ofType, ofMethod)!;
            }
            at += one.OperandType switch
            {
                OperandType.InlineNone => 0,
                OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar => 1,
                OperandType.InlineVar => 2,
                OperandType.InlineI8 or OperandType.InlineR => 8,
                OperandType.InlineSwitch => 4 + (4 * BitConverter.ToInt32(code, at)),
                _ => 4,
            };
        }
    }
}
