// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Runtime.ExceptionServices;
using Ore.Content.Formulas;
using Yarn;
using Yarn.Markup;
using Yarn.Saliency;
using YarnDialogue = Yarn.Dialogue;

namespace Ore.Dialogue.YarnSpinner;

/// <summary>Runs a talk once, along its log and on to the next pause. There it waits for something that never comes, and is let go.</summary>
internal sealed class YarnPlayer : IDialogueResponder, IVariableStorage, IContentSaliencyStrategy
{
    private const string Internal = "$Yarn.Internal.";
    private const string InternalFlag = Internal + "Once.";
    private const string ClosedTag = "closed:";

    // Between two pauses. Nothing goes back within a node, so a circle enters nodes without end.
    private const int MaximumNodes = 10_000;

    private readonly YarnScript _script;
    private readonly YarnTalks _talks;
    private readonly IScriptWorld _world;
    private readonly YarnDialogue _dialogue;
    private readonly List<string> _log;

    // The nodes that are open. There are several only in a detour.
    private readonly Stack<string> _open = [];
    private string _node;
    private int _known;
    private int _at;
    private int _entered;
    private bool _isNew;
    private bool _hasCompleted;
    private Line? _lineBefore;
    private ScriptPause _pause = new EndPause();

    public YarnPlayer(YarnScript script, YarnTalks talks, ScriptPlace place, IScriptWorld world)
    {
        (_script, _talks, _world, _node, _log) = (script, talks, world, place.Node, [.. place.Log]);
        _known = _log.Count;
        _dialogue = new YarnDialogue(this) { Program = talks.Program, Responder = this, ContentSaliencyStrategy = this };
    }

    public Program? Program { get; set; }

    public ISmartVariableEvaluator? SmartVariableEvaluator { get; set; }

    public ScriptStep Run()
    {
        // With a context, what follows a call would be posted to it and come too late.
        SynchronizationContext? context = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(null);
        try
        {
            ValueTask talk = _dialogue.StartDialogue(YarnTalks.TitleOf(_node), default);
            if (talk.IsFaulted)
            {
                talk.GetAwaiter().GetResult();
            }
        }
        catch (Exception error) when (error is not ScriptChangedException)
        {
            if (!_isNew && _known > 0)
            {
                throw new ScriptChangedException(error.Message);
            }
            ExceptionDispatchInfo.Throw(error);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(context);
        }
        return new ScriptStep(new ScriptPlace(_node, _log), _pause);
    }

    public ValueTask HandleLine(Line line, CancellationToken token)
    {
        Tell("line " + line.ID);
        _lineBefore = line;
        if (TryAnswer(out _))
        {
            return default;
        }
        _pause = new LinePause(Read(line));
        return Never();
    }

    public ValueTask<int> HandleOptions(OptionSet options, CancellationToken token)
    {
        Tell("options " + string.Join(',', options.Options.Select(option => option.Line.ID + (option.IsAvailable ? "" : " closed"))));
        Line? before = _lineBefore;
        _lineBefore = null;
        if (!options.Options.Any(option => option.IsAvailable))
        {
            return new ValueTask<int>(YarnDialogue.NoOptionSelected);
        }
        if (!TryAnswer(out string? answer))
        {
            _pause = new ChoicePause(before is { } text ? Read(text) : null, [.. options.Options.Select(option => AnswerOf(option))]);
            return new ValueTask<int>(new TaskCompletionSource<int>().Task);
        }
        return int.TryParse(answer, NumberStyles.None, CultureInfo.InvariantCulture, out int number) && number < options.Options.Length
            ? new ValueTask<int>(options.Options[number].ID)
            : throw Changed(answer);
    }

    public ValueTask HandleCommand(Command command, CancellationToken token)
    {
        Tell("do " + command.Text);
        if (TryAnswer(out _))
        {
            return default;
        }
        string[] parts = [.. CommandText.Split(command.Text)];
        _pause = new CommandPause(parts.FirstOrDefault(""), parts[Math.Min(1, parts.Length)..]);
        return Never();
    }

    [NoAllocation]
    public ValueTask HandleNodeStart(string node, CancellationToken token)
    {
        bool isReturn = _hasCompleted && _open.TryPeek(out string? open) && open == node;
        _hasCompleted = false;
        if (isReturn)
        {
            return default;
        }
        if (++_entered > MaximumNodes)
        {
            _isNew = true;
            throw Circle(node);
        }
        _open.Push(node);
        // Nothing leads back from here, so what came before is not needed again.
        if (_open.Count == 1 && _at >= _known)
        {
            _node = _talks.NameOf(node);
            _log.Clear();
            _at = _known = 0;
        }
        return default;
    }

    [NoAllocation]
    public ValueTask HandleNodeComplete(string node, CancellationToken token)
    {
        _hasCompleted = true;
        _open.TryPop(out _);
        return default;
    }

    [NoAllocation]
    public ValueTask HandleDialogueComplete() => _at < _known ? throw new ScriptChangedException("The talk is over already.") : default;

    public ValueTask PrepareForLines(List<string> lineIDs, CancellationToken token) => default;

    public bool CanCallFunction(string functionName) =>
        functionName is "dice" or "random" or "random_range" or "random_range_float" or "visited" or "visited_count" or YarnFunctions.IsHere
        || _script.Functions.ContainsKey(functionName);

    public ValueTask<IConvertible> InvokeFunction(string functionName, IConvertible[] parameters, CancellationToken token)
    {
        string text = parameters.Length > 0 ? Convert.ToString(parameters[0], CultureInfo.InvariantCulture)! : "";
        switch (functionName)
        {
            case "visited":
                return new(_dialogue.IsNodeVisited(text));
            case "visited_count":
                return new(_dialogue.GetNodeVisitCount(text));
        }
        float value = Hear($"{functionName}({string.Join(',', parameters.Select(one => Convert.ToString(one, CultureInfo.InvariantCulture)))})", () =>
            functionName switch
            {
                "dice" => _world.Random.Next(Number(0)) + 1,
                "random" => (float)_world.Random.NextDouble(),
                "random_range" => Number(0) + _world.Random.Next(Number(1) - Number(0) + 1),
                "random_range_float" => Single(0) + ((Single(1) - Single(0)) * (float)_world.Random.NextDouble()),
                YarnFunctions.IsHere => _world.IsHere(text) ? 1 : 0,
                _ => _world.Ask(_script.Functions[functionName].Name, text, parameters.Length > 1 ? Convert.ToString(parameters[1], CultureInfo.InvariantCulture) : null),
            });
        bool isFlag = functionName == YarnFunctions.IsHere
            || (_script.Functions.TryGetValue(functionName, out FormulaFunction? function) && function.Result == FormulaType.Flag);
        return new(isFlag ? value != 0 : value);

        int Number(int index) => parameters[index].ToInt32(CultureInfo.InvariantCulture);

        float Single(int index) => parameters[index].ToSingle(CultureInfo.InvariantCulture);
    }

    public VariableKind GetVariableKind(string name) => _talks.Program.GetVariableKind(name);

    public bool TryGetValue<T>(string variableName, [NotNullWhen(true)] out T? result)
    {
        if (GetVariableKind(variableName) == VariableKind.Smart)
        {
            return _dialogue.TryGetSmartVariable(variableName, out result);
        }
        bool isInternal = variableName.StartsWith(Internal, StringComparison.Ordinal);
        float value = Hear(variableName, () => isInternal ? _world.GetCount(variableName) : _world.Read(NameOf(variableName)));
        bool isFlag = isInternal
            ? variableName.StartsWith(InternalFlag, StringComparison.Ordinal)
            : _script.Names[variableName].Type == FormulaType.Flag;
        IConvertible given = isFlag ? value != 0 : value;
        result = given is T fits ? fits : (T?)Convert.ChangeType(given, typeof(T), CultureInfo.InvariantCulture);
        return result is not null;
    }

    public void SetValue(string variableName, string stringValue) =>
        throw new InvalidOperationException($"{variableName} cannot be set to a text.");

    public void SetValue(string variableName, float floatValue)
    {
        if (!Tell($"set {variableName} {ToText(floatValue)}"))
        {
            return;
        }
        if (variableName.StartsWith(Internal, StringComparison.Ordinal))
        {
            _world.SetCount(variableName, floatValue);
        }
        else
        {
            _world.SetFact(NameOf(variableName), floatValue);
        }
    }

    public void SetValue(string variableName, bool boolValue) => SetValue(variableName, boolValue ? 1f : 0f);

    public void Clear() => throw new NotSupportedException();

    // As the strategy that Yarn Spinner has by default, with the dice of the world.
    public ContentSaliencyOption? QueryBestContent(IEnumerable<ContentSaliencyOption> content)
    {
        ContentSaliencyOption[] open = [.. content.Where(option => option.FailingConditionValueCount == 0)];
        if (open.Length == 0)
        {
            return null;
        }
        string chosen = HearText("pick", () =>
        {
            ContentSaliencyOption[] best = [.. open
                .GroupBy(option => (Score: option.ComplexityScore, Views: option.ViewCountKey is { } key ? _world.GetCount(key) : 0))
                .OrderBy(group => group.Key.Views).ThenByDescending(group => group.Key.Score)
                .First()];
            return best[_world.Random.Next(best.Length)].ContentID;
        });
        return open.FirstOrDefault(option => option.ContentID == chosen) ?? throw Changed(chosen);
    }

    public void ContentWasSelected(ContentSaliencyOption content)
    {
        if (content.ViewCountKey is { } key && Tell("shown " + content.ContentID))
        {
            _world.SetCount(key, _world.GetCount(key) + 1);
        }
    }

    // Made when a talk goes in a circle.
    [IgnoreAllocation]
    private static InvalidOperationException Circle(string node) => new($"The talk goes in a circle at '{node}', without a line, an answer or a command.");

    private static ValueTask Never() => new(new TaskCompletionSource().Task);

    private static string ToText(float value) => value.ToString("R", CultureInfo.InvariantCulture);

    private static ScriptChangedException Changed(string was) => new($"There was '{was}' before.");

    private string NameOf(string variable) => _script.Names.TryGetValue(variable, out FormulaVariable? name) ? name.Name
        : throw new KeyNotFoundException($"There is no name '{variable}'.");

    // True when it happens for the first time.
    [NoAllocation]
    private bool Tell(string what)
    {
        if (_at < _known)
        {
            return _log[_at++] == what ? false : throw Changed(_log[_at - 1]);
        }
        _isNew = true;
        _log.Add(what);
        _at++;
        return true;
    }

    private float Hear(string name, Func<float> ask) => float.Parse(HearText(name, () => ToText(ask())), CultureInfo.InvariantCulture);

    private string HearText(string name, Func<string> ask)
    {
        if (_at < _known)
        {
            string known = _log[_at++];
            return known.StartsWith(name + "=", StringComparison.Ordinal) ? known[(name.Length + 1)..] : throw Changed(known);
        }
        _isNew = true;
        string value = ask();
        _log.Add(name + "=" + value);
        _at++;
        return value;
    }

    // What was answered, or false if the talk waits here now. The text of what it waits for is read only then, and not for the lines that are passed over.
    [NoAllocation]
    private bool TryAnswer([NotNullWhen(true)] out string? answer)
    {
        if (_at < _known)
        {
            _entered = 0;
            answer = _log[_at++];
            return true;
        }
        answer = null;
        return false;
    }

    private ScriptAnswer AnswerOf(OptionSet.Option option)
    {
        ScriptLine line = Read(option.Line);
        string? why = line.Tags.FirstOrDefault(tag => tag.StartsWith(ClosedTag, StringComparison.Ordinal));
        return new ScriptAnswer(line, option.IsAvailable, option.IsAvailable ? null : why?[ClosedTag.Length..]);
    }

    private ScriptLine Read(Line line)
    {
        YarnLine written = _talks.Lines.GetValueOrDefault(line.ID) ?? throw new ScriptChangedException($"There is no line '{line.ID}'.");
        string text = LineParser.ExpandSubstitutions(_script.Translations.GetValueOrDefault(line.ID, written.Text), line.Substitutions);
        (string? speaker, string words, IReadOnlyList<ScriptMark> marks) = YarnMarkup.Read(text, _script.Language);
        return new ScriptLine(line.ID, speaker, words, written.Tags) { Marks = marks };
    }
}
