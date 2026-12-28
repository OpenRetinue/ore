// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;
using System.Text.Json.Serialization;

namespace Ore.Simulation.Rules;

/// <summary>Saves a use of a rule as the name and version of the rule, and the parameters as content writes them.</summary>
internal sealed class AttachedRuleJsonConverter(IReadOnlyDictionary<string, RuleDeclaration> rules)
    : JsonConverter<AttachedRule>
{
    private const string RuleName = "rule";
    private const string VersionName = "version";
    private const string ParametersName = "parameters";

    public override AttachedRule Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        JsonElement saved = JsonElement.ParseValue(ref reader);
        string name = saved.GetProperty(RuleName).GetString()!;
        if (!rules.TryGetValue(name, out RuleDeclaration? declaration))
        {
            throw new JsonException($"The rule '{name}' is not declared.");
        }
        int version = saved.GetProperty(VersionName).GetInt32();
        return new AttachedRule(declaration, declaration.ReadParameters(saved.GetProperty(ParametersName), version));
    }

    public override void Write(Utf8JsonWriter writer, AttachedRule value, JsonSerializerOptions options)
    {
        writer.WriteStartObject();
        writer.WriteString(RuleName, value.Declaration.Name);
        writer.WriteNumber(VersionName, value.Declaration.Version);
        writer.WritePropertyName(ParametersName);
        value.Declaration.WriteParameters(writer, value.Parameters);
        writer.WriteEndObject();
    }
}
