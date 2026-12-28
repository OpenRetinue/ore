// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Globalization;
using Ore.Content.References;

namespace Ore.Content.Formulas;

/// <summary>Turns the text of one formula into steps, by recursive descent: each level of strength has its method, and
/// the weakest calls the next stronger one.</summary>
internal sealed class FormulaParser(string text, FormulaVariables variables)
{
    /// <summary>How deep parentheses may nest, so that no text can exhaust the program's stack.</summary>
    private const int MaximumNesting = 32;

    // A symbol that starts another one comes after it.
    private static readonly string[] Symbols =
        ["**", "<=", ">=", "==", "!=", "+", "-", "*", "/", "<", ">", "?", ":", "(", ")", ","];

    private enum TokenKind
    {
        End,
        Number,
        Name,
        Symbol,
    }

    private static readonly (string Symbol, FormulaOperation Operation)[] Comparisons =
    [
        ("<", FormulaOperation.Less),
        ("<=", FormulaOperation.LessOrEqual),
        (">", FormulaOperation.Greater),
        (">=", FormulaOperation.GreaterOrEqual),
        ("==", FormulaOperation.Equal),
        ("!=", FormulaOperation.NotEqual),
    ];

    private readonly List<FormulaStep> _steps = [];
    private readonly List<FormulaCall> _calls = [];
    private TokenKind _kind;
    private int _start;
    private int _end;
    private int _nesting;
    private int _stackCount;
    private int _stackSize;

    private ReadOnlySpan<char> Token => text.AsSpan(_start.._end);

    public (FormulaStep[] Steps, FormulaCall[] Calls, int StackSize, int PlaceCount) Parse(FormulaType result)
    {
        Advance();
        int start = _start;
        FormulaType type = Condition();
        if (_kind != TokenKind.End)
        {
            throw Fault("an operator is expected");
        }
        if (FormulaType.Common(type, result) != result)
        {
            throw Fault($"it gives {type}, and {result} is needed", start);
        }
        int places = GivePlaces();
        return ([.. _steps], [.. _calls], _stackSize, places);
    }

    // What several steps read gets a place after the stack, where the first of them that runs leaves it for the others.
    private int GivePlaces()
    {
        int places = 0;
        for (int first = 0; first < _steps.Count; first++)
        {
            FormulaStep read = _steps[first];
            if (read.Place > 0 || read.Operation is not (FormulaOperation.Variable or FormulaOperation.Base or FormulaOperation.Call) || _steps.LastIndexOf(read) == first)
            {
                continue;
            }
            int place = _stackSize + places++;
            for (int index = first; index < _steps.Count; index++)
            {
                if (_steps[index] == read)
                {
                    _steps[index] = read with { Place = place };
                }
            }
        }
        return places;
    }

    // Adds a jump whose end is not known yet, for LandHere.
    private int AddJump(FormulaOperation operation, int stackChange)
    {
        Add(new FormulaStep(operation), stackChange);
        return _steps.Count - 1;
    }

    private void LandHere(int jump) => _steps[jump] = _steps[jump] with { Variable = _steps.Count };

    // either [ "?" comparison ":" comparison ]
    private FormulaType Condition()
    {
        int start = _start;
        FormulaType condition = Either();
        if (!Take("?"))
        {
            return condition;
        }
        if (condition.IsChoice)
        {
            throw Fault("a choice is no condition", start);
        }
        int toSecond = AddJump(FormulaOperation.JumpUnless, -1);
        FormulaType first = Comparison();
        Refuse("a condition inside a condition needs parentheses", "?", "and", "or");
        Expect(":");
        // Only one of the two values is on the stack in the end.
        int toEnd = AddJump(FormulaOperation.Jump, -1);
        LandHere(toSecond);
        start = _start;
        FormulaType second = Comparison();
        Refuse("a condition inside a condition needs parentheses", "?", "and", "or");
        LandHere(toEnd);
        return FormulaType.Common(first, second)
            ?? throw Fault($"{first} and {second} cannot stand for each other", start);
    }

    // both { "or" both }
    private FormulaType Either() => Join("or", FormulaOperation.Or, FormulaOperation.JumpIfAny, Both);

    // not { "and" not }
    private FormulaType Both() => Join("and", FormulaOperation.And, FormulaOperation.JumpIfNone, Not);

    private FormulaType Join(string word, FormulaOperation operation, FormulaOperation jump, Func<FormulaType> part)
    {
        int start = _start;
        FormulaType type = part();
        while (Is(word))
        {
            NeedFlag(type, start);
            Advance();
            int overRight = AddJump(jump, 0);
            start = _start;
            NeedFlag(part(), start);
            Add(new FormulaStep(operation), -1);
            LandHere(overRight);
            type = FormulaType.Flag;
        }
        return type;
    }

    // "not" value | comparison
    private FormulaType Not()
    {
        if (!Take("not"))
        {
            return Comparison();
        }
        int start = _start;
        FormulaType type = Value();
        Refuse("'not' before a comparison needs parentheses", "<", "<=", ">", ">=", "==", "!=");
        NeedFlag(type, start);
        Add(new FormulaStep(FormulaOperation.Not), 0);
        return FormulaType.Flag;
    }

    // sum [ ( "<" | "<=" | ">" | ">=" ) sum | ( "==" | "!=" ) ( sum | name of a choice ) ]
    private FormulaType Comparison()
    {
        int start = _start;
        FormulaType left = Sum();
        foreach ((string symbol, FormulaOperation operation) in Comparisons)
        {
            if (!Take(symbol))
            {
                continue;
            }
            bool isOrder = operation is not (FormulaOperation.Equal or FormulaOperation.NotEqual);
            int second = _start;
            if (left.IsChoice && !isOrder)
            {
                NameOf(left);
            }
            else
            {
                FormulaType right = Sum();
                if (isOrder)
                {
                    NeedNumber(left, start);
                    NeedNumber(right, second);
                }
                else if (right.IsChoice || FormulaType.Common(left, right) is null)
                {
                    throw Fault($"{left} cannot be compared with {right}", second);
                }
            }
            Refuse("comparing the result of a comparison needs parentheses", "<", "<=", ">", ">=", "==", "!=");
            Add(new FormulaStep(operation), -1);
            return isOrder ? FormulaType.Comparison : FormulaType.Flag;
        }
        return left;
    }

    // One of the names of a choice, which the text can only give after the choice.
    private void NameOf(FormulaType choice)
    {
        int value = _kind == TokenKind.Name ? choice.Values.ToList().IndexOf(Token.ToString()) : -1;
        if (value < 0)
        {
            throw Fault($"one of the names {string.Join(", ", choice.Values)} is expected");
        }
        Add(new FormulaStep(FormulaOperation.Number, value), 1);
        Advance();
    }

    // product { ( "+" | "-" ) product }
    private FormulaType Sum()
    {
        int start = _start;
        FormulaType type = Product();
        while (true)
        {
            FormulaOperation operation;
            if (Take("+"))
            {
                operation = FormulaOperation.Add;
            }
            else if (Take("-"))
            {
                operation = FormulaOperation.Subtract;
            }
            else
            {
                return type;
            }
            NeedNumber(type, start);
            start = _start;
            NeedNumber(Product(), start);
            Add(new FormulaStep(operation), -1);
            type = FormulaType.Number;
        }
    }

    // negation { ( "*" | "/" ) negation }
    private FormulaType Product()
    {
        int start = _start;
        FormulaType type = Negation();
        while (true)
        {
            FormulaOperation operation;
            if (Take("*"))
            {
                operation = FormulaOperation.Multiply;
            }
            else if (Take("/"))
            {
                operation = FormulaOperation.Divide;
            }
            else
            {
                return type;
            }
            NeedNumber(type, start);
            start = _start;
            NeedNumber(Negation(), start);
            Add(new FormulaStep(operation), -1);
            type = FormulaType.Number;
        }
    }

    // "-" value | power
    private FormulaType Negation()
    {
        if (!Take("-"))
        {
            return Power();
        }
        int start = _start;
        FormulaType type = Value();
        Refuse("the power of a negative value needs parentheses", "**");
        NeedNumber(type, start);
        Add(new FormulaStep(FormulaOperation.Negate), 0);
        return FormulaType.Number;
    }

    // value [ "**" [ "-" ] value ]
    private FormulaType Power()
    {
        int start = _start;
        FormulaType type = Value();
        if (!Take("**"))
        {
            return type;
        }
        NeedNumber(type, start);
        bool isNegative = Take("-");
        start = _start;
        NeedNumber(Value(), start);
        Refuse("a power of a power needs parentheses", "**");
        if (isNegative)
        {
            Add(new FormulaStep(FormulaOperation.Negate), 0);
        }
        Add(new FormulaStep(FormulaOperation.Power), -1);
        return FormulaType.Number;
    }

    // number | name [ "(" id [ "," id ] ")" ] | "base" "(" name ")" | function of values "(" condition { "," condition } ")" | "(" condition ")"
    private FormulaType Value()
    {
        if (_kind == TokenKind.Number)
        {
            float number = float.Parse(Token, NumberStyles.Float, CultureInfo.InvariantCulture);
            if (!float.IsFinite(number))
            {
                throw Fault($"{Token} is too large");
            }
            Add(new FormulaStep(FormulaOperation.Number, number), 1);
            Advance();
            return FormulaType.Number;
        }
        if (_kind == TokenKind.Name)
        {
            return Name();
        }
        if (Is("("))
        {
            Open();
            FormulaType type = Condition();
            Expect(")");
            _nesting--;
            return type;
        }
        throw Fault("a number, a name or '(' is expected");
    }

    private void Open()
    {
        if (++_nesting > MaximumNesting)
        {
            throw Fault($"parentheses nest deeper than {MaximumNesting}");
        }
        Advance();
    }

    // "base" is a word only before "(", so a variable can have that name too.
    private FormulaType Name()
    {
        string name = Token.ToString();
        if (text.AsSpan(_end).TrimStart().StartsWith('('))
        {
            return name == FormulaVariables.BaseWord ? Base()
                : FormulaVariables.ValueFunctions.TryGetValue(name, out (FormulaOperation Operation, int Count) function) ? OfValues(name, function.Operation, function.Count)
                : Call(name);
        }
        int variable = variables.IndexOf(name)
            ?? throw Fault(variables.AddedBy.TryGetValue(name, out string? call) ? $"'{name}' exists only in a game that calls {call}"
                : variables.WrittenAs.TryGetValue(name, out string? written) && variables.IndexOf(written) is not null ? $"'{name}' is written '{written}'"
                : variables.IndexOfFunction(name) is null ? $"there is no variable '{name}'"
                : $"'{name}' needs an id in parentheses");
        Add(new FormulaStep(FormulaOperation.Variable, Variable: variable), 1);
        Advance();
        return variables.TypeOf(variable);
    }

    private FormulaType Base()
    {
        Advance();
        Advance();
        string name = Token.ToString();
        if (_kind != TokenKind.Name)
        {
            throw Fault($"'{FormulaVariables.BaseWord}' needs a name in parentheses");
        }
        int variable = variables.IndexOf(name) ?? throw Fault($"there is no variable '{name}'");
        if (!variables.HasBase(variable))
        {
            throw Fault($"'{name}' has no base value");
        }
        Add(new FormulaStep(FormulaOperation.Base, Variable: variable), 1);
        Advance();
        Expect(")");
        return variables.TypeOf(variable);
    }

    private FormulaType OfValues(string name, FormulaOperation operation, int count)
    {
        int nameStart = _start;
        Advance();
        Open();
        int given = 0;
        if (!Is(")"))
        {
            do
            {
                int start = _start;
                NeedNumber(Condition(), start);
                given++;
            }
            while (Take(","));
        }
        if (given != count && Is(")"))
        {
            throw Fault($"'{name}' takes {(count == 1 ? "one value" : $"{count} values")} and has {given}", nameStart);
        }
        Expect(")");
        _nesting--;
        Add(new FormulaStep(operation), 1 - count);
        return FormulaType.Number;
    }

    // The id is everything up to ")", since it may have characters that a name cannot have. It may stand in quotation marks, as a text
    // in Yarn needs it.
    private FormulaType Call(string name)
    {
        int index = variables.IndexOfFunction(name)
            ?? throw Fault(variables.WrittenAs.TryGetValue(name, out string? written) && variables.IndexOfFunction(written) is not null
                ? $"'{name}' is written '{written}'"
                : $"there is no function '{name}'");
        FormulaFunction function = variables.FunctionAt(index);
        Advance();
        int length = text.AsSpan(_end).IndexOf(')');
        string inside = length < 0 ? "" : text.Substring(_end, length);
        int comma = function.Second is null ? -1 : inside.IndexOf(',', StringComparison.Ordinal);
        if (function.Second is not null && comma < 0)
        {
            throw Fault($"'{name}' needs two ids in parentheses, with a comma between them");
        }
        IDefinitionReference first = function.Refer(ReadId(name, comma < 0 ? inside : inside[..comma]));
        FormulaCall call = new(index, first, function.ReferSecond?.Invoke(ReadId(name, inside[(comma + 1)..]), first));
        int same = _calls.FindIndex(call.AsksTheSameAs);
        Add(new FormulaStep(FormulaOperation.Call, Variable: same < 0 ? _calls.Count : same), 1);
        _calls.Add(call);
        _end += length + 1;
        Advance();
        return function.Result;
    }

    private DefinitionId ReadId(string name, string text)
    {
        string id = text.Trim();
        if (id.StartsWith('"') && id.IndexOf('"', 1) == id.Length - 1)
        {
            id = id[1..^1];
        }
        if (id.Length == 0)
        {
            throw Fault($"'{name}' needs an id in parentheses");
        }
        if (id.Contains('"', StringComparison.Ordinal))
        {
            throw Fault($"the quotation marks around the id of '{name}' do not match");
        }
        return DefinitionId.TryCreate(id, out DefinitionId argument) ? argument : throw Fault($"'{id}' cannot be an id");
    }

    private void NeedNumber(FormulaType type, int start)
    {
        if (!type.IsNumber)
        {
            throw Fault($"a number is needed, not {type}", start);
        }
    }

    private void NeedFlag(FormulaType type, int start)
    {
        if (!type.IsFlag)
        {
            throw Fault($"a flag or a comparison is needed, not {type}", start);
        }
    }

    private bool Is(string symbol) => _kind == TokenKind.Symbol && Token.SequenceEqual(symbol);

    private bool Take(string symbol)
    {
        bool isNext = Is(symbol);
        if (isNext)
        {
            Advance();
        }
        return isNext;
    }

    private void Expect(string symbol)
    {
        if (!Take(symbol))
        {
            throw Fault($"'{symbol}' is expected");
        }
    }

    private void Refuse(string why, params ReadOnlySpan<string> symbols)
    {
        foreach (string symbol in symbols)
        {
            if (Is(symbol))
            {
                throw Fault(why);
            }
        }
    }

    private void Add(FormulaStep step, int stackChange)
    {
        _steps.Add(step);
        _stackCount += stackChange;
        _stackSize = Math.Max(_stackSize, _stackCount);
    }

    private void Advance()
    {
        ReadOnlySpan<char> rest = text.AsSpan(_end).TrimStart();
        _start = text.Length - rest.Length;
        (_kind, int length) = TokenAt(rest);
        _end = _start + length;
    }

    private (TokenKind Kind, int Length) TokenAt(ReadOnlySpan<char> rest)
    {
        if (rest.IsEmpty)
        {
            return (TokenKind.End, 0);
        }
        if (NumberLength(rest) is > 0 and int number)
        {
            return (TokenKind.Number, number);
        }
        if (FormulaVariables.NameLength(rest) is > 0 and int name)
        {
            if (FormulaVariables.IsWord(rest[..name]))
            {
                return (TokenKind.Symbol, name);
            }
            while (rest[name..].StartsWith('.') && FormulaVariables.NameLength(rest[(name + 1)..]) is > 0 and int next)
            {
                name += 1 + next;
            }
            return (TokenKind.Name, name);
        }
        foreach (string symbol in Symbols)
        {
            if (rest.StartsWith(symbol))
            {
                return (TokenKind.Symbol, symbol.Length);
            }
        }
        throw Fault($"'{rest[0]}' is not part of a formula");
    }

    // digits [ "." digits ] [ exponent ] | "." digits [ exponent ], where an exponent is "e" [ "+" | "-" ] digits.
    private static int NumberLength(ReadOnlySpan<char> text)
    {
        int length = DigitCount(text);
        if (length < text.Length && text[length] == '.' && DigitCount(text[(length + 1)..]) is > 0 and int decimals)
        {
            length += 1 + decimals;
        }
        if (length == 0 || length == text.Length || text[length] is not ('e' or 'E'))
        {
            return length;
        }
        int sign = length + 1 < text.Length && text[length + 1] is '+' or '-' ? 1 : 0;
        int exponent = DigitCount(text[(length + 1 + sign)..]);
        return exponent > 0 ? length + 1 + sign + exponent : length;
    }

    private static int DigitCount(ReadOnlySpan<char> text)
    {
        int end = text.IndexOfAnyExceptInRange('0', '9');
        return end < 0 ? text.Length : end;
    }

    private FormatException Fault(string message) => Fault(message, _start);

    private FormatException Fault(string message, int start) =>
        new($"The formula '{text}' is wrong at character {start + 1}: {message}.");
}
