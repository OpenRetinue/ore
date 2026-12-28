// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Collections;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using Ore.Simulation.Rules;

namespace Ore.Simulation.Definitions;

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(ThingRecord))]
internal sealed partial class RecordForms : JsonSerializerContext
{
    private static readonly HashSet<Type> Records = [typeof(ThingRecord), typeof(HeldRecord), typeof(EntityRecord), typeof(RecordedRule), typeof(RecordedValue)];

    // Not at the start, when the other part of this class may not have made its own yet.
    public static JsonTypeInfo<ThingRecord> Thing => field ??= (JsonTypeInfo<ThingRecord>)new JsonSerializerOptions(Default.Options)
    {
        TypeInfoResolver = ((IJsonTypeInfoResolver)Default).WithAddedModifier(LeaveOutWhatIsUsual),
    }.GetTypeInfo(typeof(ThingRecord));

    public static JsonTypeInfo<EntityRecord> Entity => field ??= (JsonTypeInfo<EntityRecord>)Thing.Options.GetTypeInfo(typeof(EntityRecord));

    // There are many records, and most of what they could say is as usual. To hold nothing is not, where the definition gives something.
    private static void LeaveOutWhatIsUsual(JsonTypeInfo type)
    {
        foreach (JsonPropertyInfo property in Records.Contains(type.Type) ? type.Properties : [])
        {
            bool canBeEmpty = property.PropertyType == typeof(IReadOnlyList<HeldRecord>);
            bool isUsuallyOne = property.Name is "count" or "version";
            property.ShouldSerialize = (_, value) => value is not (null or false) && !(isUsuallyOne && value is 1) && (canBeEmpty || value is string || value is not IEnumerable many || many.GetEnumerator().MoveNext());
        }
    }
}
