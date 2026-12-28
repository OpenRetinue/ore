// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Ore.Godot;

/// <summary>Writes what a <see cref="ScenePreview"/> answers to an order.</summary>
internal static class PreviewAnswer
{
    private static readonly JsonSerializerOptions AsWritten = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>Gives the answer in JSON.</summary>
    /// <param name="line">The order.</param>
    /// <param name="faults">What went wrong.</param>
    /// <param name="job">What was done, or null for nothing.</param>
    /// <param name="path">The file that was written, or null for none.</param>
    public static string Write(string line, IReadOnlyList<string> faults, PreviewJob? job, string? path)
    {
        JsonObject answer = new() { ["order"] = line, ["ok"] = faults.Count == 0 };
        if (job?.Shown is { } shown)
        {
            (answer["from"], answer["to"]) = (Math.Round(shown.First, 3), Math.Round(shown.Last, 3));
        }
        if (path is not null)
        {
            (answer["pictures"], answer["file"]) = (job!.Pictures, path);
        }
        if (job?.LateScripts.Count > 0)
        {
            answer["lateScripts"] = ListOf(job.LateScripts);
        }
        answer["faults"] = ListOf(faults);
        return answer.ToJsonString(AsWritten);
    }

    private static JsonArray ListOf(IEnumerable<string> texts) => new([.. texts.Select(static one => JsonValue.Create(one))]);
}
