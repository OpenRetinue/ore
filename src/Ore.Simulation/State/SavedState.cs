// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;

namespace Ore.Simulation.State;

/// <summary>A save that was read and whose kinds and versions are known. Its state is not read yet.</summary>
internal sealed class SavedState
{
    /// <summary>The version of the save around the states, which have versions of their own.</summary>
    public const int Format = 1;

    public const string FormatName = "format";
    public const string LastSerialName = "lastSerial";
    public const string EntitiesName = "entities";
    public const string StatesName = "states";

    private static readonly JsonDocumentOptions Options = new() { AllowDuplicateProperties = false };

    private SavedState(uint lastSerial, EntityId[] entities, List<(StateKind Kind, JsonElement Saved)> states, string[] gone)
    {
        Gone = gone;
        LastSerial = lastSerial;
        Entities = entities;
        States = states;
    }

    public uint LastSerial { get; }

    public EntityId[] Entities { get; }

    public List<(StateKind Kind, JsonElement Saved)> States { get; }

    /// <summary>The names of states that were left out, since nothing declares them any more.</summary>
    public string[] Gone { get; }

    /// <exception cref="InvalidDataException">The text is not a save, a kind is not declared, or a version cannot be
    /// read.</exception>
    public static SavedState Parse(StateSchema schema, ReadOnlySpan<byte> json)
    {
        try
        {
            JsonElement root = JsonElement.Parse(json, Options);
            int format = root.GetProperty(FormatName).GetInt32();
            if (format != Format)
            {
                throw new InvalidDataException($"The save has format {format}, and this version reads {Format}.");
            }
            uint lastSerial = root.GetProperty(LastSerialName).GetUInt32();
            EntityId[] entities = [.. root.GetProperty(EntitiesName).EnumerateArray().Select(entity => new EntityId(entity.GetUInt64()))];
            List<(StateKind Kind, JsonElement Saved)> states = new(schema.Kinds.Length);
            List<string> gone = [];
            foreach (JsonProperty state in root.GetProperty(StatesName).EnumerateObject())
            {
                // Each read of the name makes a new string.
                string name = state.Name;
                if (schema.TryGetKind(name, out StateKind? kind))
                {
                    ThrowIfOtherVersion(kind, state.Value);
                    states.Add((kind, state.Value));
                }
                else if (schema.MayBeGone(name))
                {
                    gone.Add(name);
                }
                else
                {
                    throw new InvalidDataException($"The save has '{name}', which is not declared.");
                }
            }
            return new SavedState(lastSerial, entities, states, [.. gone]);
        }
        catch (Exception error) when (error is not InvalidDataException)
        {
            throw new InvalidDataException($"This is not a save: {error.Message}", error);
        }
    }

    private static void ThrowIfOtherVersion(StateKind kind, JsonElement saved)
    {
        int version = saved.GetProperty("version").GetInt32();
        if (version != kind.Version)
        {
            throw new InvalidDataException($"'{kind}' was saved in version {version}, which version {kind.Version} cannot read.");
        }
    }
}
