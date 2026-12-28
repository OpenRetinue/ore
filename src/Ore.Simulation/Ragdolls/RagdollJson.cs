// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;
using Ore.Physics.Ragdolls;
using Ore.Simulation.State;

namespace Ore.Simulation.Ragdolls;

/// <summary>Saves a fall as <c>{ "settleTick": 120, "bones": [[position, orientation, velocity, angular velocity], ...] }</c>, each bone as
/// 13 numbers.</summary>
internal sealed class FallingJsonConverter : JsonConverter<Falling>
{
    private const int Numbers = 13;

    public override Falling Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        Expect(ref reader, JsonTokenType.StartObject);
        long settleTick = 0;
        Span<BoneMotion> bones = stackalloc BoneMotion[RagdollMotion.MostBones];
        int count = 0;
        Span<float> numbers = stackalloc float[Numbers];
        while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
        {
            string? name = reader.GetString();
            reader.Read();
            if (name == "settleTick")
            {
                settleTick = reader.GetInt64();
                continue;
            }
            if (name != "bones")
            {
                throw new JsonException($"A fall has no '{name}'.");
            }
            Expect(ref reader, JsonTokenType.StartArray);
            while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
            {
                if (count == bones.Length)
                {
                    throw new JsonException($"A fall has at most {RagdollMotion.MostBones} bones.");
                }
                FloatArrayJson.Read(ref reader, numbers);
                bones[count++] = new(
                    new(numbers[0], numbers[1], numbers[2]),
                    new(numbers[3], numbers[4], numbers[5], numbers[6]),
                    new(numbers[7], numbers[8], numbers[9]),
                    new(numbers[10], numbers[11], numbers[12]));
            }
        }
        return new Falling(settleTick) { Motion = new RagdollMotion(bones[..count]) };
    }

    public override void Write(Utf8JsonWriter writer, Falling value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteStartObject();
        writer.WriteNumber("settleTick", value.SettleTick);
        writer.WriteStartArray("bones");
        foreach (BoneMotion bone in value.Motion.AsSpan())
        {
            (Vector3 p, Quaternion q, Vector3 v, Vector3 a) = (bone.Position, bone.Orientation, bone.Velocity, bone.AngularVelocity);
            FloatArrayJson.Write(writer, [p.X, p.Y, p.Z, q.X, q.Y, q.Z, q.W, v.X, v.Y, v.Z, a.X, a.Y, a.Z]);
        }
        writer.WriteEndArray();
        writer.WriteEndObject();
    }

    internal static void Expect(ref Utf8JsonReader reader, JsonTokenType type)
    {
        if (reader.TokenType != type)
        {
            throw new JsonException($"Expected {type}, not {reader.TokenType}.");
        }
    }
}

/// <summary>Saves where the bones lie as <c>[[position, orientation], ...]</c>, each bone as 7 numbers.</summary>
internal sealed class FallenPoseJsonConverter : JsonConverter<FallenPose>
{
    private const int Numbers = 7;

    public override FallenPose Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        FallingJsonConverter.Expect(ref reader, JsonTokenType.StartArray);
        Span<BonePose> bones = stackalloc BonePose[RagdollMotion.MostBones];
        int count = 0;
        Span<float> numbers = stackalloc float[Numbers];
        while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
        {
            if (count == bones.Length)
            {
                throw new JsonException($"A body has at most {RagdollMotion.MostBones} bones.");
            }
            FloatArrayJson.Read(ref reader, numbers);
            bones[count++] = new(new(numbers[0], numbers[1], numbers[2]), new(numbers[3], numbers[4], numbers[5], numbers[6]));
        }
        return new FallenPose(bones[..count]);
    }

    public override void Write(Utf8JsonWriter writer, FallenPose value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteStartArray();
        foreach (BonePose bone in value.AsSpan())
        {
            FloatArrayJson.Write(writer, [bone.Position.X, bone.Position.Y, bone.Position.Z, bone.Orientation.X, bone.Orientation.Y, bone.Orientation.Z, bone.Orientation.W]);
        }
        writer.WriteEndArray();
    }
}

[JsonSerializable(typeof(Falling))]
[JsonSerializable(typeof(FallenPose))]
internal sealed partial class RagdollForms : JsonSerializerContext;
