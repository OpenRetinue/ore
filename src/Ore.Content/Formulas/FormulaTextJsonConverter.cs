// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Buffers;
using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Ore.Content.Reading;
using Ore.Content.References;

namespace Ore.Content.Formulas;

/// <summary>
/// Reads what is written as a formula. Equal texts give the same one, which is safe because it never changes. Only those with
/// functions are read anew each time, since a catalog gives them the definitions.
/// </summary>
public abstract class FormulaTextJsonConverter<T> : JsonConverter<T>, IReadsReferences
    where T : class
{
    private readonly FormulaVariables _variables;
    private readonly ConcurrentDictionary<string, T> _read = new(StringComparer.Ordinal);

    private protected FormulaTextJsonConverter(FormulaVariables variables)
    {
        ArgumentNullException.ThrowIfNull(variables);
        _variables = variables;
    }

    IEnumerable<Type> IReadsReferences.Kinds => _variables.ArgumentKinds;

    private protected abstract T Parse(string text, FormulaVariables variables);

    private protected abstract bool HasFunctions(T value);

    /// <summary>Reads a formula from a JSON text or number. A text that is not a formula, or any other JSON, is a <see cref="JsonException"/> that says what is wrong.</summary>
    public override T Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        string text = reader.TokenType switch
        {
            JsonTokenType.String => SharedTextJsonConverter.Read(ref reader, options)!,
            JsonTokenType.Number => Encoding.UTF8.GetString(
                reader.HasValueSequence ? reader.ValueSequence.ToArray() : reader.ValueSpan),
            _ => throw new JsonException("A formula is a text or a number."),
        };
        try
        {
            if (_read.TryGetValue(text, out T? known))
            {
                return known;
            }
            T value = Parse(text, _variables);
            return HasFunctions(value) ? value : _read.GetOrAdd(text, value);
        }
        catch (FormatException error)
        {
            throw new JsonException(error.Message, error);
        }
    }

    /// <summary>Writes the formula as the text that it was read from.</summary>
    public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.ToString());
}
