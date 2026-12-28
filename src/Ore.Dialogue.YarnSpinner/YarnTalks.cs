// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;
using System.Text.Json.Serialization;
using Yarn;

namespace Ore.Dialogue.YarnSpinner;

/// <summary>Compiled talks, without their texts' files. A game can ship these and leave out the compiler.</summary>
public sealed class YarnTalks
{
    private readonly byte[] _program;

    // Only those of mods, since the others are the same.
    private readonly Dictionary<string, string> _namesOfTitles;

    /// <param name="program">What Yarn Spinner has compiled, as it writes it.</param>
    /// <param name="lines">The texts by their id.</param>
    /// <param name="nodes">The settings of each node.</param>
    public YarnTalks(
        byte[] program, IReadOnlyDictionary<string, YarnLine> lines, IReadOnlyDictionary<string, ConversationSettings> nodes)
    {
        ArgumentNullException.ThrowIfNull(program);
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentNullException.ThrowIfNull(nodes);
        (_program, Lines, Nodes) = (program, lines, nodes);
        Program = Program.Parser.ParseFrom(program);
        _namesOfTitles = nodes.Keys.Where(static name => name.Contains(':', StringComparison.Ordinal)).ToDictionary(TitleOf, StringComparer.Ordinal);
    }

    /// <summary>The texts by their id, for translators.</summary>
    public IReadOnlyDictionary<string, YarnLine> Lines { get; }

    /// <summary>The nodes at which a talk can begin, also the name of each group. One of a mod is <c>my_mod:Shop</c> here and <c>my_mod_Shop</c> in
    /// Yarn, which has no <c>:</c> in titles.</summary>
    public IReadOnlyDictionary<string, ConversationSettings> Nodes { get; }

    internal Program Program { get; }

    internal static string TitleOf(string name) => name.Replace(':', '_');

    internal string NameOf(string title) => _namesOfTitles.GetValueOrDefault(title, title);

    /// <summary>Reads what <see cref="Write"/> has written.</summary>
    /// <exception cref="JsonException">It is something else.</exception>
    public static YarnTalks Read(Stream stream)
    {
        YarnTalksForm form = JsonSerializer.Deserialize(stream, YarnForms.Default.YarnTalksForm) ?? throw new JsonException("There is nothing.");
        return new YarnTalks(form.Program, form.Lines, form.Nodes);
    }

    /// <summary>Writes the compiled program, the texts and the settings to a stream, so that <see cref="Read"/> can load them without the compiler.</summary>
    public void Write(Stream stream) => JsonSerializer.Serialize(stream, new YarnTalksForm(_program, Lines, Nodes), YarnForms.Default.YarnTalksForm);
}

internal sealed record YarnTalksForm(
    byte[] Program, IReadOnlyDictionary<string, YarnLine> Lines, IReadOnlyDictionary<string, ConversationSettings> Nodes);

[JsonSourceGenerationOptions(RespectNullableAnnotations = true, RespectRequiredConstructorParameters = true)]
[JsonSerializable(typeof(YarnTalksForm))]
internal sealed partial class YarnForms : JsonSerializerContext;
