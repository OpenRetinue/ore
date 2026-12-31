// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.RegularExpressions;
using Google.Protobuf;
using Ore.Content;
using Ore.Content.Formulas;
using Ore.Simulation.Facts;
using Yarn;
using Yarn.Compiler;

namespace Ore.Dialogue.YarnSpinner.Compiler;

/// <summary>Compiles some files once and collects what is wrong.</summary>
internal sealed partial class YarnCompilation(
    string folder, IReadOnlyDictionary<string, string> texts, YarnCompilerOptions options, List<ContentProblem> problems)
{
    private const int LanguageVersion = 3;
    private const string Internal = "$Yarn.Internal.";
    private const string InternalOnce = Internal + "Once.";

    private readonly Dictionary<string, FormulaVariable> _names = new(StringComparer.Ordinal);
    private readonly HashSet<string> _doubles = new(StringComparer.Ordinal);

    public YarnTalks? Run()
    {
        CompilationJob job = CompilationJob.CreateFromInputs(
            texts.Select(text => (ISourceInput)new CompilationJob.Raw { Name = text.Key, Source = text.Value }), Declare(out IType[] types), LanguageVersion);
        job.TypeDeclarations = [.. types];
        CompilationResult result = Yarn.Compiler.Compiler.Compile(job);
        CheckNodes(result);
        CheckDiagnostics(result);
        CheckDeclarations(result);
        CheckLines(result);
        if (result.Program is not { } program || result.ContainsErrors || _doubles.Count > 0)
        {
            return null;
        }
        foreach (NodeDebugInfo node in result.ProjectDebugInfo?.Nodes ?? [])
        {
            CheckInstructions(program, program.Nodes[node.NodeName], node);
        }
        CheckOnce(result, program);
        Dictionary<string, ConversationSettings> settings = ReadSettings(result, program);
        return new YarnTalks(
            program.ToByteArray(),
            result.StringTable!.ToDictionary(
                line => line.Key,
                line => new YarnLine(line.Value.text ?? "", [.. line.Value.metadata.Where(tag => tag != line.Key)]),
                StringComparer.Ordinal),
            settings);
    }

    [GeneratedRegex(@"\{\d+\}")]
    private static partial Regex Placeholder();

    private List<Declaration> Declare(out IType[] types)
    {
        List<Declaration> declarations = [];
        Dictionary<FormulaType, EnumType> choices = [];
        HashSet<string> choiceNames = new(StringComparer.Ordinal);
        foreach (FormulaVariable name in YarnScript.VariablesIn(options.Names))
        {
            string yarn = YarnScript.NameInYarn(name.Name);
            if (!_names.TryAdd(yarn, name))
            {
                ReportBoth(_names[yarn].Name, name.Name, yarn);
                continue;
            }
            IType type = name.Type == FormulaType.Flag ? Types.Boolean : name.Type.Values.Count > 0 ? ChoiceOf(name) : Types.Number;
            declarations.Add(Declaration.CreateVariable(yarn, type, name.Type == FormulaType.Flag ? false : 0f, null));
        }
        Dictionary<string, string> functions = new(StringComparer.Ordinal);
        foreach (FormulaFunction function in YarnScript.FunctionsIn(options.Names))
        {
            string yarn = YarnScript.FunctionInYarn(function.Name);
            if (!functions.TryAdd(yarn, function.Name))
            {
                ReportBoth(functions[yarn], function.Name, yarn);
                continue;
            }
            declarations.Add(FunctionOf(yarn, function.Result == FormulaType.Flag ? Types.Boolean : Types.Number, takesTwo: function.Second is not null));
        }
        declarations.Add(FunctionOf(YarnFunctions.IsHere, Types.Boolean));
        types = [.. choices.Values];
        return declarations;

        void ReportBoth(string first, string second, string yarn) => problems.Add(new ContentProblem
        {
            Path = folder,
            Code = YarnErrors.Name,
            Message = $"'{first}' and '{second}' are both '{yarn}' in a text. Call one of them something else.",
        });

        EnumType ChoiceOf(FormulaVariable name)
        {
            if (!choices.TryGetValue(name.Type, out EnumType? choice))
            {
                string ownName = (options.Names.RoleOf(name.Name) is { } role ? name.Name[(role.Length + 1)..] : name.Name).Replace('.', '_');
                EnumTypeBuilder builder = new EnumTypeBuilder()
                    .WithName(choiceNames.Add(ownName) ? ownName : YarnScript.NameInYarn(name.Name)[1..])
                    .WithRawType(Types.Number);
                for (int index = 0; index < name.Type.Values.Count; index++)
                {
                    builder = builder.WithCase(name.Type.Values[index], (float)index, "");
                }
                choice = builder.EnumType;
                choices.Add(name.Type, choice);
            }
            return choice;
        }

        static Declaration FunctionOf(string name, IType result, bool takesTwo = false)
        {
            FunctionTypeBuilder type = new FunctionTypeBuilder().WithParameter(Types.String);
            return new DeclarationBuilder().WithName(name).WithType((takesTwo ? type.WithParameter(Types.String) : type).WithReturnType(result).FunctionType).Declaration;
        }
    }

    // Yarn has no ':' in titles, so a node of a mod has its name in front with '_', as a fact has.
    private string NameOf(string title, string? file) =>
        ContentSources.SourceOf(file ?? "", folder) is { } mod && title.StartsWith(mod + "_", StringComparison.Ordinal) ? $"{mod}:{title[(mod.Length + 1)..]}" : title;

    private void CheckNodes(CompilationResult result)
    {
        Dictionary<string, NodeMetadata> first = new(StringComparer.Ordinal);
        foreach (NodeMetadata node in result.NodeMetadata ?? [])
        {
            string title = TitleOf(node);
            if (ContentSources.SourceOf(node.Uri ?? "", folder) is { } mod && NameOf(title, node.Uri) == title)
            {
                Report(YarnErrors.Name, $"The title '{title}' is in a file of '{mod}', so it has to begin with '{mod}_'.", node.Uri, LineOf(node, "title"));
            }
            else if (!first.TryAdd(title, node) && NameOf(title, node.Uri) != NameOf(title, first[title].Uri))
            {
                _doubles.Add(title);
                Report(YarnErrors.Name, $"'{first[title].Uri}' has a node with the title '{title}' too. Call one of them something else.", node.Uri, LineOf(node, "title"));
            }
        }
    }

    private static string TitleOf(NodeMetadata node) => node.NodeGroup is { Length: > 0 } group ? group : node.Title ?? node.UniqueTitle ?? "";

    private void CheckDiagnostics(CompilationResult result)
    {
        foreach (Diagnostic diagnostic in result.Diagnostics)
        {
            if (diagnostic.Code == DiagnosticDescriptor.DuplicateNodeTitle.Code && _doubles.Any(title => diagnostic.Message.Contains(title, StringComparison.Ordinal)))
            {
                continue;
            }
            bool isNode = diagnostic.Code == DiagnosticDescriptor.UndefinedNode.Code;
            bool isFunction = diagnostic.Code == DiagnosticDescriptor.UseOfUndeclaredFunctionsInV4IsDeprecated.Code;
            if (isNode || isFunction || diagnostic.Severity == Diagnostic.DiagnosticSeverity.Error)
            {
                string message = isFunction ? "The game has no such function." : diagnostic.Message;
                Report(isFunction ? YarnErrors.Name : YarnErrors.Syntax, message, diagnostic.FileName, diagnostic.Range);
            }
        }
    }

    // Yarn makes a variable of each name that it does not know.
    private void CheckDeclarations(CompilationResult result)
    {
        foreach (Declaration declaration in result.Declarations)
        {
            if (declaration.IsVariable && !declaration.Name.StartsWith(Internal, StringComparison.Ordinal) && !_names.ContainsKey(declaration.Name))
            {
                Report(
                    YarnErrors.Name,
                    declaration.IsImplicit
                        ? $"The game has no fact or name '{declaration.Name}'."
                        : $"'{declaration.Name}' is declared in a text. Write it down as a fact of the game instead.",
                    declaration.SourceFileName,
                    declaration.Range);
            }
        }
    }

    private void CheckLines(CompilationResult result)
    {
        foreach (StringInfo line in result.StringTable?.Values ?? [])
        {
            if (line.isImplicitTag)
            {
                Report(YarnErrors.MissingId, "The line has no id, such as #line:a1b2c3. The command 'ysc tag' writes them.", line.fileName, line.lineNumber);
            }
            // Only the kinds of plural depend on the language, and any will do here.
            if (YarnMarkup.Check(line.text ?? "", "en") is { } wrong)
            {
                Report(YarnErrors.Syntax, $"The markup cannot be read: {wrong}. A marker without an end is written [x /].", line.fileName, line.lineNumber);
            }
        }
    }

    private void CheckInstructions(Program program, Node node, NodeDebugInfo places)
    {
        for (int index = 0; index < node.Instructions.Count; index++)
        {
            Instruction instruction = node.Instructions[index];
            if (instruction.InstructionTypeCase == Instruction.InstructionTypeOneofCase.StoreVariable)
            {
                string variable = instruction.StoreVariable.VariableName;
                FactName? fact = _names.TryGetValue(variable, out FormulaVariable? name) ? options.Names.Find(name.Name) : null;
                if (name is not null && (fact is null || fact.Fact.KeptBy is not null))
                {
                    string why = fact is null ? "is no fact, so it cannot be set" : $"is set only by {fact.Fact.KeptBy}";
                    ReportAt(index, YarnErrors.Name, $"'{variable}' {why}. A command can change the world.");
                }
            }
            else if (instruction.InstructionTypeCase == Instruction.InstructionTypeOneofCase.RunCommand)
            {
                IReadOnlyList<string> words = CommandText.Split(instruction.RunCommand.CommandText);
                string?[] arguments = [.. words.Skip(1).Select(word => Placeholder().IsMatch(word) ? null : word)];
                if (options.Commands.Check(words.FirstOrDefault(""), arguments) is { } problem)
                {
                    ReportAt(index, YarnErrors.Command, problem);
                }
            }
            // The arguments and how many there are come just before the call. One that is worked out is checked during the talk, and so is one before it.
            else if (instruction.InstructionTypeCase == Instruction.InstructionTypeOneofCase.CallFunc)
            {
                string function = instruction.CallFunc.FunctionName;
                FormulaFunction? asked = options.Names.Functions.FirstOrDefault(one => YarnScript.FunctionInYarn(one.Name) == function);
                string? last = TextAt(index - 2);
                if (asked?.Second is not { } second)
                {
                    CheckArgument(index, function, asked, asked?.Argument, last);
                }
                else if (last is not null)
                {
                    IDefinition? one = CheckArgument(index, function, asked, asked.Argument, TextAt(index - 3));
                    IDefinition? other = CheckArgument(index, function, null, second, last);
                    if (one is not null && other is not null && asked.FindFault(one, other) is { } fault)
                    {
                        ReportAt(index, ContentErrors.Invalid, fault);
                    }
                }
            }
        }

        string? TextAt(int index) =>
            index >= 0 && node.Instructions[index] is { InstructionTypeCase: Instruction.InstructionTypeOneofCase.PushString } text ? text.PushString.Value : null;

        // What the argument names, if nothing is wrong with it.
        IDefinition? CheckArgument(int index, string function, FormulaFunction? asked, Type? kind, string? argument)
        {
            if (argument is null)
            {
                return null;
            }
            if (function is "visited" or "visited_count")
            {
                if (!program.Nodes.ContainsKey(argument))
                {
                    ReportAt(index, YarnErrors.Name, $"There is no node '{argument}'.");
                }
            }
            else if (function == YarnFunctions.IsHere)
            {
                if (!options.Names.Roles.Contains(argument))
                {
                    ReportAt(index, YarnErrors.Name, $"There is no role '{argument}'.");
                }
            }
            else if (options.FindDefinition is { } find && kind is not null)
            {
                bool isId = DefinitionId.TryCreate(argument, out DefinitionId id);
                if (!isId || find(kind, id) is not { } definition)
                {
                    ReportAt(index, ContentErrors.UnknownDefinition, isId && options.DenyDefinition is { } deny ? deny(kind, id) : $"There is no {kind.Name} with the id '{argument}'.");
                }
                else if (asked?.FindFault(definition) is { } fault)
                {
                    ReportAt(index, ContentErrors.Invalid, fault);
                }
                else
                {
                    return definition;
                }
            }
            return null;
        }

        void ReportAt(int index, ContentErrorCode code, string message) =>
            Report(code, message, places.FileName, places.GetLineInfo(index).Range);
    }

    // Yarn remembers what was shown once under the id of a line or under the subtitle of a node. For anything else it takes the number of
    // the line in the file, which a change of the text above it moves.
    private void CheckOnce(CompilationResult result, Program program)
    {
        HashSet<string> reported = new(StringComparer.Ordinal);
        foreach (NodeDebugInfo places in result.ProjectDebugInfo?.Nodes ?? [])
        {
            Node node = program.Nodes[places.NodeName];
            for (int index = 0; index < node.Instructions.Count; index++)
            {
                if (node.Instructions[index] is not { InstructionTypeCase: Instruction.InstructionTypeOneofCase.PushVariable } instruction
                    || !instruction.PushVariable.VariableName.StartsWith(InternalOnce, StringComparison.Ordinal))
                {
                    continue;
                }
                string id = instruction.PushVariable.VariableName[InternalOnce.Length..];
                NodeMetadata? owner = result.NodeMetadata?.FirstOrDefault(one => one.UniqueTitle == id);
                if (result.StringTable!.ContainsKey(id) || owner?.Subtitle is { Length: > 0 } || !reported.Add(id))
                {
                    continue;
                }
                Report(
                    YarnErrors.MissingId,
                    owner is not null
                        ? "A node with 'when: once' needs a header 'subtitle:', so that a save can find it again."
                        : "A block with <<once>> has no id, so a save could not find it again. Put <<once>> at the end of a line or an answer, "
                            + "or set a fact and ask for it with <<if>>.",
                    places.FileName,
                    places.GetLineInfo(index).Range);
            }
        }
    }

    private Dictionary<string, ConversationSettings> ReadSettings(CompilationResult result, Program program)
    {
        Dictionary<string, ConversationSettings> settings = new(StringComparer.Ordinal);
        foreach (NodeMetadata written in result.NodeMetadata ?? [])
        {
            // Yarn leaves out a node without content, and whoever goes there would end the talk.
            if (!program.Nodes.TryGetValue(written.UniqueTitle ?? "", out Node? node))
            {
                Report(
                    YarnErrors.Syntax,
                    "The node has no content. If it is meant to do nothing, write <<return>> in it.",
                    written.Uri,
                    LineOf(written, "title"));
                continue;
            }
            ConversationSettings own = YarnHeaders.Read(
                node.Headers.Select(header => KeyValuePair.Create(header.Key, header.Value)),
                (key, message) => Report(YarnErrors.Header, message, written.Uri, LineOf(written, key)));
            settings.Add(NameOf(node.Name, written.Uri), own);
            if (written.NodeGroup is { Length: > 0 } title && NameOf(title, written.Uri) is var group && !settings.TryAdd(group, own) && settings[group] != own)
            {
                Report(
                    YarnErrors.Header,
                    $"Another node of the group '{group}' says otherwise how the talk behaves. All of them need the same headers.",
                    written.Uri,
                    LineOf(written, "title"));
            }
        }
        return settings;
    }

    private int? LineOf(NodeMetadata node, string header)
    {
        string[] lines = texts.GetValueOrDefault(node.Uri ?? "", "").Split('\n');
        for (int index = Math.Max(0, node.HeaderStartLine); index < Math.Min(lines.Length, node.BodyStartLine + 1); index++)
        {
            if (lines[index].TrimStart().StartsWith(header, StringComparison.Ordinal)
                && lines[index].TrimStart()[header.Length..].TrimStart().StartsWith(':'))
            {
                return index + 1;
            }
        }
        return null;
    }

    // Yarn Spinner counts from 0, and below 0 is nowhere.
    private void Report(ContentErrorCode code, string message, string? file, Yarn.Compiler.Range range) =>
        Report(code, message, file, range.Start.Line >= 0 ? range.Start.Line + 1 : null, range.Start.Character + 1);

    private void Report(ContentErrorCode code, string message, string? file, int? line, int column = 1) => problems.Add(new ContentProblem
    {
        Path = file is not null && texts.ContainsKey(file) ? file : folder,
        Code = code,
        Message = message,
        Line = line,
        Column = line is null ? null : column,
    });
}
