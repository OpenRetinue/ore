// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Setup;
using Ore.Simulation.Statuses;
using Ore.Simulation.Things;

namespace Ore.Presentation.Cues;

/// <summary>The setup call of cues for a game.</summary>
public static class CueRules
{
    /// <summary>Reads the cues of a game from a folder of its content.</summary>
    /// <param name="setup">The game.</param>
    /// <param name="folder">The folder.</param>
    /// <param name="moments">The names of the moments that the game tells besides those of <see cref="CueEvents"/>. When it is given, a cue with
    /// another <c>on</c> is a content problem.</param>
    /// <param name="lasting">The names that cue sources give for what lasts. When it is given, a cue with another <c>while</c> is a content problem, unless it
    /// begins with <c>placed:</c>, or with <c>status:</c> and names a status of the content or a kind of them.</param>
    public static DefinitionCatalog<CueDefinition> AddCues(
        this GameSetup setup, string folder = "cues", IReadOnlySet<string>? moments = null, IReadOnlySet<string>? lasting = null)
    {
        ArgumentNullException.ThrowIfNull(setup);
        DefinitionCatalog<CueDefinition> cues = setup.Content.AddDefinitions<CueDefinition>(folder, check: cue => CheckNames(cue, moments, lasting, setup.Content));
        setup.AddLastStep(() => setup.Content.FindAll<PlacedCue>(nested: true)
            .Where(found => !cues.All.Any(cue => cue.While == PlacedCue.Prefix + found.Value.What))
            .Select(static found => found.Problem($"No cue has \"while\": \"{PlacedCue.Prefix}{found.Value.What}\", so nothing is shown.", ".what")));
        return cues;
    }

    private static IEnumerable<DefinitionFault> CheckNames(CueDefinition cue, IReadOnlySet<string>? moments, IReadOnlySet<string>? lasting, ContentCatalog content)
    {
        foreach (DefinitionFault fault in CueDefinition.Check(cue))
        {
            yield return fault;
        }
        if (moments is not null && cue.On is { } on && !moments.Contains(on) && !CueEvents.Moments.Contains(on))
        {
            yield return new DefinitionFault("$.on", $"The game tells no moment '{on}'.");
        }
        if (lasting is not null && cue.While is { } name && !lasting.Contains(name) && !name.StartsWith(PlacedCue.Prefix, StringComparison.Ordinal) && !IsOfStatus(name, content))
        {
            yield return new DefinitionFault("$.while", $"No cue source gives '{name}'.");
        }
    }

    private static bool IsOfStatus(string name, ContentCatalog content) =>
        name.StartsWith(StatusCueSource.Prefix, StringComparison.Ordinal)
            && DefinitionId.TryCreate(name[StatusCueSource.Prefix.Length..], out DefinitionId id)
            && content.FindAll<StatusDefinition>().Any(found => found.Value.Id == id || found.Value.Kind == id);
}
