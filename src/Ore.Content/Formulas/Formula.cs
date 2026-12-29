// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Globalization;
using Ore.Content.References;
namespace Ore.Content.Formulas;

/// <summary>
/// A number worked out from variables, written in content as text such as <c>20 + 3 * level</c>. Values are in single
/// precision. Evaluating allocates nothing, and a formula can be evaluated on several threads at once.
/// </summary>
/// <remarks>
/// <para>From the strongest to the weakest: <c>**</c> (power), <c>-</c> before a value, <c>* /</c>, <c>+ -</c>,
/// <c>&lt; &lt;= &gt; &gt;= == !=</c>, <c>not</c>, <c>and</c>, <c>or</c>, and <c>condition ? a : b</c>, where any number but 0
/// is true. Operators of equal strength work from left to right.</para>
/// <para><c>&lt; &lt;= &gt; &gt;=</c> give 1 or 0, which is a flag and a number. Any other flag is no number: write
/// <c>met_smith ? 5 : 0</c>. A choice can only be compared with one of its names, which comes second, as in
/// <c>mood != angry</c>.</para>
/// <para><c>base(strength)</c> gives the base value of a name that has one, see <see cref="FormulaVariable.HasBase"/>.</para>
/// <para><c>floor(a)</c> and <c>ceil(a)</c> give the next whole number below and above, <c>min(a, b)</c> and <c>max(a, b)</c> the smaller and the larger of
/// two.</para>
/// <para>Shapes that languages read differently need parentheses: <c>a ** b ** c</c>, <c>-a ** b</c>,
/// <c>a &lt; b &lt; c</c>, <c>not a == b</c>, and <c>and</c>, <c>or</c> or a condition directly inside the values of a
/// condition.</para>
/// </remarks>
public sealed class Formula : IHoldsReferences
{
    private readonly string _text;
    private readonly FormulaStep[] _steps;
    private readonly FormulaCall[] _calls;
    private readonly int _stackSize;
    private readonly int _placeCount;

    private Formula(string text, FormulaStep[] steps, FormulaCall[] calls, int stackSize, int placeCount = 0)
    {
        _text = text;
        _steps = steps;
        _calls = calls;
        _stackSize = stackSize;
        _placeCount = placeCount;
        Current = [.. VariablesOf(FormulaOperation.Variable)];
        Variables = [.. Current.Union(VariablesOf(FormulaOperation.Base))];
        Functions = [.. calls.Select(call => call.Function).Distinct()];
    }

    /// <summary>The variables it reads, by their index in the <see cref="FormulaVariables"/> it was read with.</summary>
    public IReadOnlyList<int> Variables { get; }

    /// <summary>Those of <see cref="Variables"/> that it does not only read in <c>base(name)</c>.</summary>
    public IReadOnlyList<int> Current { get; }

    /// <summary>Whether it reads the base value of a variable, in <c>base(name)</c>.</summary>
    public bool ReadsBase(int variable) => Array.Exists(_steps, step => step.Operation == FormulaOperation.Base && step.Variable == variable);

    /// <summary>The functions it asks, by their index.</summary>
    public IReadOnlyList<int> Functions { get; }

    /// <summary>Each function that it asks, by its index, with the id that it asks about. One that takes two is there once for each.</summary>
    public IEnumerable<(int Function, DefinitionId Argument)> Calls => _calls.SelectMany(static call => call.Arguments, static (call, argument) => (call.Function, argument.Id));

    /// <summary>The ids of one kind that its functions ask about.</summary>
    public IEnumerable<DefinitionId> ArgumentsOf<T>()
        where T : class, IDefinition =>
        _calls.SelectMany(static call => call.Arguments).Where(static argument => argument.Kind == typeof(T)).Select(static argument => argument.Id);

    /// <summary>Whether one of its functions asks about an id, of one kind and however the case is written. It makes no list, so it can be asked often.</summary>
    public bool AsksAbout<T>(string id)
        where T : class, IDefinition
    {
        foreach (FormulaCall call in _calls)
        {
            if (IsAbout<T>(call.Argument, id) || (call.Second is { } second && IsAbout<T>(second, id)))
            {
                return true;
            }
        }
        return false;
    }

    private static bool IsAbout<T>(IDefinitionReference argument, string id) =>
        argument.Kind == typeof(T) && string.Equals(argument.Id.Value, id, StringComparison.OrdinalIgnoreCase);

    internal IEnumerable<IDefinitionReference> References => _calls.SelectMany(static call => call.Arguments);

    IEnumerable<IDefinitionReference> IHoldsReferences.References => References;

    /// <exception cref="FormatException">The text is not a formula, uses a name that is not in
    /// <paramref name="variables"/>, gives a flag or a choice, or has no variables and gives no finite number.</exception>
    public static Formula Parse(string text, FormulaVariables variables) => Parse(text, variables, FormulaType.Number);

    internal static Formula Parse(string text, FormulaVariables variables, FormulaType result)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(variables);
        (FormulaStep[] steps, FormulaCall[] calls, int stackSize, int placeCount) = new FormulaParser(text, variables).Parse(result);
        Formula formula = new(text, steps, calls, stackSize, placeCount);
        if (formula.Variables.Count > 0 || calls.Length > 0)
        {
            return formula;
        }
        float value = formula.Run(null);
        return float.IsFinite(value)
            ? new Formula(text, [new FormulaStep(FormulaOperation.Number, value)], [], 1)
            : throw new FormatException($"The formula '{text}' does not give a finite number.");
    }

    /// <summary>A formula that is only a number.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The number is not finite.</exception>
    public static Formula FromNumber(float number) =>
        float.IsFinite(number)
            ? new(number.ToString("R", CultureInfo.InvariantCulture), [new FormulaStep(FormulaOperation.Number, number)], [], 1)
            : throw new ArgumentOutOfRangeException(nameof(number), number, "A number in a formula is finite.");

    /// <summary>Whether it reads nothing, so that it has the same value for every scope, also for none.</summary>
    public bool IsConstant => Variables.Count == 0 && Functions.Count == 0;

    /// <summary>The value for a scope. It is not finite when the operations give no finite number, as when dividing by
    /// zero. If a function has no answer, which is <see cref="float.NaN"/>, the formula has none either. The left side comes before the right, and the
    /// scope is not asked for what decides nothing: the right side of <c>and</c> and <c>or</c> once the left one settles it, and the branch of
    /// <c>? :</c> that is not taken. It is asked once for each name, <c>base(name)</c> and function with the same ids, however often the formula has it.</summary>
    public float Evaluate(IFormulaScope? scope)
    {
        if (!IsConstant)
        {
            ArgumentNullException.ThrowIfNull(scope);
        }
        return Run(scope);
    }

    /// <summary>Asks a scope for everything that the formula can read, also in a branch that would not be taken, such as to find what the scope lacks.</summary>
    public void ReadAll(IFormulaScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        foreach (FormulaStep step in _steps)
        {
            if (step.Operation is FormulaOperation.Variable or FormulaOperation.Base or FormulaOperation.Call)
            {
                Read(step, scope);
            }
        }
    }

    /// <summary>The text it was read from.</summary>
    public override string ToString() => _text;

    private IEnumerable<int> VariablesOf(FormulaOperation operation) =>
        _steps.Where(step => step.Operation == operation).Select(static step => step.Variable).Distinct();

    // The scope is null only for a formula without variables and functions.
    private float Run(IFormulaScope? scope)
    {
        // The places of what is read several times come after the stack. NaN stands for what is not read yet, since any reader may have been skipped.
        Span<float> stack = stackalloc float[_stackSize + _placeCount];
        stack[_stackSize..].Fill(float.NaN);
        int count = 0;
        for (int index = 0; index < _steps.Length; index++)
        {
            FormulaStep step = _steps[index];
            switch (step.Operation)
            {
                case FormulaOperation.Number:
                    stack[count++] = step.Number;
                    break;
                case FormulaOperation.Variable or FormulaOperation.Base or FormulaOperation.Call:
                    float value = step.Place > 0 ? stack[step.Place] : float.NaN;
                    if (float.IsNaN(value))
                    {
                        value = Read(step, scope!);
                        if (step.Operation == FormulaOperation.Call && float.IsNaN(value))
                        {
                            return float.NaN;
                        }
                        if (step.Place > 0)
                        {
                            stack[step.Place] = value;
                        }
                    }
                    stack[count++] = value;
                    break;
                case FormulaOperation.Jump:
                    index = step.Variable - 1;
                    break;
                case FormulaOperation.JumpUnless:
                    if (stack[--count] == 0)
                    {
                        index = step.Variable - 1;
                    }
                    break;
                case FormulaOperation.JumpIfNone:
                    if (stack[count - 1] == 0)
                    {
                        index = step.Variable - 1;
                    }
                    break;
                case FormulaOperation.JumpIfAny:
                    if (stack[count - 1] != 0)
                    {
                        stack[count - 1] = 1;
                        index = step.Variable - 1;
                    }
                    break;
                case FormulaOperation.Not:
                    stack[count - 1] = stack[count - 1] == 0 ? 1 : 0;
                    break;
                case FormulaOperation.Negate:
                    stack[count - 1] = -stack[count - 1];
                    break;
                case FormulaOperation.Floor:
                    stack[count - 1] = MathF.Floor(stack[count - 1]);
                    break;
                case FormulaOperation.Ceiling:
                    stack[count - 1] = MathF.Ceiling(stack[count - 1]);
                    break;
                default:
                    count--;
                    stack[count - 1] = Combine(step.Operation, stack[count - 1], stack[count]);
                    break;
            }
        }
        return stack[0];
    }

    private float Read(in FormulaStep step, IFormulaScope scope)
    {
        if (step.Operation != FormulaOperation.Call)
        {
            return step.Operation == FormulaOperation.Base ? scope.BaseOf(step.Variable) : scope.ValueOf(step.Variable);
        }
        FormulaCall call = _calls[step.Variable];
        return call.Second is null ? scope.ValueOf(call.Function, call.Argument.Definition)
            : scope.ValueOf(call.Function, call.Argument.Definition, call.Second.Definition);
    }

    private static float Combine(FormulaOperation operation, float left, float right) => operation switch
    {
        FormulaOperation.Add => left + right,
        FormulaOperation.Subtract => left - right,
        FormulaOperation.Multiply => left * right,
        FormulaOperation.Divide => left / right,
        FormulaOperation.Power => MathF.Pow(left, right),
        FormulaOperation.Minimum => MathF.Min(left, right),
        FormulaOperation.Maximum => MathF.Max(left, right),
        FormulaOperation.Less => left < right ? 1 : 0,
        FormulaOperation.LessOrEqual => left <= right ? 1 : 0,
        FormulaOperation.Greater => left > right ? 1 : 0,
        FormulaOperation.GreaterOrEqual => left >= right ? 1 : 0,
        FormulaOperation.Equal => left == right ? 1 : 0,
        FormulaOperation.NotEqual => left != right ? 1 : 0,
        FormulaOperation.And => left != 0 && right != 0 ? 1 : 0,
        FormulaOperation.Or => left != 0 || right != 0 ? 1 : 0,
        _ => throw new InvalidOperationException($"{operation} does not combine two values."),
    };
}
