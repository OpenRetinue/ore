// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;
using System.Text.Json.Serialization;

namespace Ore.Content.Formulas;

/// <summary>Something that always holds, never, or while a condition does. Content writes <c>true</c>, <c>false</c> or the condition, as in <c>not user.is_led</c>. Code can give a <see cref="bool"/>.</summary>
[JsonConverter(typeof(FlagOrConditionJsonConverter))]
public readonly record struct FlagOrCondition : IHoldsFormulas
{
    private readonly bool _isAlways;

    private FlagOrCondition(bool isAlways) => _isAlways = isAlways;

    /// <param name="condition">The condition that decides.</param>
    public FlagOrCondition(Condition condition)
    {
        ArgumentNullException.ThrowIfNull(condition);
        If = condition;
    }

    /// <summary>The condition that decides, or null for one that <see cref="IsAlways"/> or <see cref="IsNever"/>.</summary>
    public Condition? If { get; }

    /// <summary>Whether it holds without a condition.</summary>
    public bool IsAlways => _isAlways;

    /// <summary>Whether it never holds, which is the default.</summary>
    public bool IsNever => !_isAlways && If is null;

    IEnumerable<Formula> IHoldsFormulas.Formulas => If is null ? [] : [If.Formula];

    /// <summary>One without a condition.</summary>
    public static FlagOrCondition FromBoolean(bool holds) => new(holds);

    /// <inheritdoc cref="FromBoolean"/>
    public static implicit operator FlagOrCondition(bool holds) => FromBoolean(holds);

    /// <summary>As content writes it.</summary>
    public override string ToString() => If?.ToString() ?? (_isAlways ? "true" : "false");
}

/// <summary>Reads a <see cref="FlagOrCondition"/> from true, false or the text of a condition.</summary>
public sealed class FlagOrConditionJsonConverter : JsonConverter<FlagOrCondition>
{
    /// <inheritdoc/>
    public override FlagOrCondition Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => reader.TokenType switch
    {
        JsonTokenType.True => true,
        JsonTokenType.False => false,
        JsonTokenType.String => new FlagOrCondition(NestedJson.Read<Condition>(ref reader, options)),
        _ => throw new JsonException("It is true, false or the text of a condition."),
    };

    /// <inheritdoc/>
    public override void Write(Utf8JsonWriter writer, FlagOrCondition value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        if (value.If is { } condition)
        {
            JsonSerializer.Serialize(writer, condition, options);
        }
        else
        {
            writer.WriteBooleanValue(value.IsAlways);
        }
    }
}
