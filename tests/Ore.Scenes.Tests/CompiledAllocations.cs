// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.RegularExpressions;
using AsmResolver.DotNet;
using AsmResolver.DotNet.Code.Cil;
using AsmResolver.DotNet.Signatures;
using AsmResolver.PE.DotNet.Cil;
using AsmResolver.PE.DotNet.Metadata.Tables;

namespace Ore.Scenes.Tests;

/// <summary>Finds what allocates in the compiled code of methods that are marked <c>[NoAllocation]</c>. The compiler has turned each collection expression, closure, iterator, copy of a record and boxed
/// value into an instruction there, so a new form of the language needs no new rule.</summary>
internal static partial class CompiledAllocations
{
    private static readonly string[] Copies = ["ToArray", "ToList", "ToString", "ToStringAndClear"];

    /// <returns>A line for each place: the method, and what it makes. Places on the way to an exception, in constructors that are not marked themselves, and those marked <c>[IgnoreAllocation]</c> are left out.</returns>
    public static IEnumerable<string> FindIn(ModuleDefinition module)
    {
        foreach (MethodDefinition method in module.GetAllTypes().SelectMany(static type => type.Methods))
        {
            MethodDefinition source = GetSource(method);
            if (method.CilMethodBody is not { Instructions: CilInstructionCollection instructions } || (source.IsConstructor && !IsMarkedItself(source)) || !IsMarked(source, "NoAllocation") || IsMarked(source, "IgnoreAllocation"))
            {
                continue;
            }
            HashSet<int> failing = FindFailing(instructions);
            for (int index = 0; index < instructions.Count; index++)
            {
                if (!failing.Contains(instructions[index].Offset) && Describe(method, instructions, index, module.RuntimeContext) is string made)
                {
                    yield return $"{source.DeclaringType!.FullName}.{source.Name}: {made}";
                }
            }
        }
    }

    private static string? Describe(MethodDefinition method, CilInstructionCollection instructions, int index, RuntimeContext? context) => (instructions[index].OpCode.Code, instructions[index].Operand) switch
    {
        (CilCode.Newobj, IMethodDescriptor { DeclaringType: ITypeDescriptor made }) when IsClass(made, context) && !IsKept(instructions, index) => $"new {GetName(made)}",
        (CilCode.Newarr, ITypeDescriptor element) when !IsKept(instructions, index) => $"new {GetName(element)}[]",
        (CilCode.Box, TypeSpecification { Signature: GenericParameterSignature parameter }) when !IsOnlyAsked(instructions, index) && !IsClass(parameter, method, context) => "boxed type parameter",
        (CilCode.Box, ITypeDescriptor boxed) when boxed is not TypeSpecification { Signature: GenericParameterSignature } && !IsClass(boxed, context) => $"boxed {GetName(boxed)}",
        (CilCode.Call or CilCode.Callvirt, IMethodDescriptor { DeclaringType: ITypeDescriptor type } called) => (type.FullName, called.Name?.Value) switch
        {
            ("System.Linq.Enumerable", string name) => $"query {name}",
            ("System.Activator", "CreateInstance") => "new of a type parameter",
            ("System.String", "Concat" or "Format" or "Join" or "Substring") => $"string by {called.Name}",
            (_, "<Clone>$") => $"copy of {GetName(type)}",
            (_, string name) when type.Name is not ['<', ..] && IsEnumeratorOnHeap(name, called.Signature!.ReturnType, context) => $"enumerator of {GetName(type)}",
            (_, string name) when Copies.Contains(name) => $"{GetName(type)}.{name}",
            _ => null,
        },
        _ => null,
    };

    /// <summary>Whether what is made is made once: it goes into a static field of the compiler at once, as a delegate without captures does, or into one that was empty.</summary>
    private static bool IsKept(CilInstructionCollection instructions, int made) =>
        instructions.Skip(made + 1).FirstOrDefault(static next => next.OpCode.Code != CilCode.Dup) is { OpCode.Code: CilCode.Stsfld, Operand: IFieldDescriptor field }
        && (field.DeclaringType!.Name!.ToString().StartsWith('<')
            || (made >= 4 && instructions[made - 1].OpCode.Code == CilCode.Pop && instructions[made - 2].OpCode.Code is CilCode.Brtrue or CilCode.Brtrue_S
                && instructions[made - 4] is { OpCode.Code: CilCode.Ldsfld, Operand: IFieldDescriptor asked } && asked.Name == field.Name));

    private static bool IsEnumeratorOnHeap(string method, TypeSignature given, RuntimeContext? context) =>
        given.Name!.StartsWith("IEnumerator", StringComparison.Ordinal) || (method == "GetEnumerator" && given is not GenericParameterSignature && IsClass(given, context));

    /// <summary>Whether a value of a type parameter is boxed only to look at its type or whether it is there, which the runtime does without a box.</summary>
    private static bool IsOnlyAsked(CilInstructionCollection instructions, int boxed) =>
        instructions[instructions[boxed + 1].OpCode.Code == CilCode.Isinst ? boxed + 2 : boxed + 1].OpCode.Code is CilCode.Brtrue or CilCode.Brtrue_S or CilCode.Brfalse or CilCode.Brfalse_S or CilCode.Ldnull;

    /// <summary>The offsets of the instructions from which each way ends in an exception.</summary>
    private static HashSet<int> FindFailing(CilInstructionCollection instructions)
    {
        HashSet<int> failing = [];
        int before;
        do
        {
            before = failing.Count;
            for (int index = instructions.Count - 1; index >= 0; index--)
            {
                CilInstruction instruction = instructions[index];
                int next = instruction.Offset + instruction.Size;
                if (instruction.OpCode.FlowControl switch
                {
                    CilFlowControl.Throw => true,
                    CilFlowControl.Return => false,
                    CilFlowControl.Branch => failing.Contains(((ICilLabel)instruction.Operand!).Offset),
                    CilFlowControl.ConditionalBranch => failing.Contains(next) && (instruction.Operand as IList<ICilLabel> ?? [(ICilLabel)instruction.Operand!]).All(target => failing.Contains(target.Offset)),
                    _ => failing.Contains(next),
                })
                {
                    failing.Add(instruction.Offset);
                }
            }
        }
        while (failing.Count > before);
        return failing;
    }

    /// <summary>The method in the source that a method which the compiler made for a lambda, a local function or an iterator belongs to.</summary>
    private static MethodDefinition GetSource(MethodDefinition method)
    {
        TypeDefinition type = method.DeclaringType!;
        string? name = GetSourceName(method.Name!);
        while (type is { DeclaringType: TypeDefinition outer, Name.Value: ['<', ..] nested })
        {
            name = GetSourceName(nested) ?? name;
            type = outer;
        }
        MethodDefinition[] named = name is null ? [] : [.. type.Methods.Where(one => one.Name == name)];
        return named.Length <= 1 ? named.FirstOrDefault() ?? method : named.FirstOrDefault(one => Uses(one, FindNumber(method) ?? FindNumber(method.DeclaringType!))) ?? method;
    }

    private static string? GetSourceName(string name) => name.StartsWith('<') && FindEnd(name) is > 1 and int end ? name[1..end] : null;

    // What the compiler makes for a method has its number in the name, which tells overloads apart.
    private static string? FindNumber(IMemberDescriptor made) => MadeFor().Match(made.Name!.ToString()) is { Success: true } match ? match.Groups[1].Value : null;

    private static bool Uses(MethodDefinition method, string? number) => number is not null && method.CilMethodBody?.Instructions.Any(one =>
        one.Operand is IMethodDescriptor used && (FindNumber(used) == number || (used.DeclaringType is { } type && FindNumber(type) == number))) == true;

    [GeneratedRegex(@"^<.*>(?:c__DisplayClass|\w__(?:\w*\|)?)(\d+)")]
    private static partial Regex MadeFor();

    // An implementation of a generic interface has brackets in its name.
    private static int FindEnd(string name)
    {
        int depth = 0;
        for (int index = 0; index < name.Length; index++)
        {
            depth += name[index] switch { '<' => 1, '>' => -1, _ => 0 };
            if (depth == 0)
            {
                return index;
            }
        }
        return -1;
    }

    /// <summary>The name without type arguments.</summary>
    private static string? GetName(ITypeDescriptor type) => type is TypeSpecification { Signature: GenericInstanceTypeSignature made } ? made.GenericType.Name : type.Name;

    private static bool IsClass(ITypeDescriptor type, RuntimeContext? context) => type.TryGetIsValueType(context) == false;

    private static bool IsClass(GenericParameterSignature signature, MethodDefinition method, RuntimeContext? context)
    {
        GenericParameter parameter = (signature.ParameterType == GenericParameterType.Method ? method.GenericParameters : method.DeclaringType!.GenericParameters)[signature.Index];
        return parameter.Attributes.HasFlag(GenericParameterAttributes.ReferenceTypeConstraint) || parameter.Constraints.Any(one =>
            one.Constraint is { FullName: not "System.ValueType" } type && type.Resolve(context, out TypeDefinition? found) == ResolutionStatus.Success && found is { IsInterface: false });
    }

    private static bool IsMarkedItself(MethodDefinition method) => method.CustomAttributes.Any(static found => found.Type?.Name == "NoAllocation");

    private static bool IsMarked(MethodDefinition method, string attribute)
    {
        TypeDefinition declaring = method.DeclaringType!;
        if (Has(method) || declaring.Properties.Any(property => (property.GetMethod == method || property.SetMethod == method) && Has(property)))
        {
            return true;
        }
        RuntimeContext? context = declaring.DeclaringModule?.RuntimeContext;
        for (TypeDefinition? type = declaring; type is not null && IsOurs(type); type = Find(type.BaseType))
        {
            if (Has(type) || type.Methods.Any(IsOverridden) || type.Interfaces.Any(implemented => Find(implemented.Interface) is TypeDefinition contract && IsOurs(contract) && contract.Methods.Any(IsOverridden)))
            {
                return true;
            }
        }
        return false;

        TypeDefinition? Find(ITypeDescriptor? type)
        {
            TypeDefinition? found = null;
            type?.Resolve(context, out found);
            return found;
        }

        static bool IsOurs(TypeDefinition type) => type.DeclaringModule?.Name?.Value.StartsWith("Ore.", StringComparison.Ordinal) == true;

        bool Has(IHasCustomAttribute one) => one.CustomAttributes.Any(found => found.Type?.Name == attribute);

        bool IsOverridden(MethodDefinition other) => other.IsVirtual && other != method && method.IsVirtual && method.Name!.Value[(method.Name.Value.LastIndexOf('.') + 1)..] == other.Name && other.Parameters.Count == method.Parameters.Count && Has(other);
    }
}
