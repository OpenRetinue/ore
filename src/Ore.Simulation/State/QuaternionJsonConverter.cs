// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Ore.Simulation.State;

/// <summary>Saves a quaternion as <c>[x, y, z, w]</c>.</summary>
public sealed class QuaternionJsonConverter : JsonConverter<Quaternion>
{
    /// <inheritdoc/>
    public override Quaternion Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        Span<float> components = stackalloc float[4];
        FloatArrayJson.Read(ref reader, components);
        return new Quaternion(components[0], components[1], components[2], components[3]);
    }

    /// <inheritdoc/>
    public override void Write(Utf8JsonWriter writer, Quaternion value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        FloatArrayJson.Write(writer, [value.X, value.Y, value.Z, value.W]);
    }
}
