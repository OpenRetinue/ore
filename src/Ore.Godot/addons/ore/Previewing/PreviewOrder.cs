// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

#nullable enable
using System;
using System.Diagnostics.CodeAnalysis;
using System.Linq;

namespace Ore.Godot;

/// <summary>A line from outside that tells a <see cref="ScenePreview"/> what to do next.</summary>
/// <param name="Line">As it was written.</param>
/// <param name="Job">What is to be done, or null for the end of the preview.</param>
internal sealed record PreviewOrder(string Line, PreviewArguments? Job)
{
    /// <summary>Reads an order. A file is the rest of the line, so its name may have spaces.</summary>
    /// <param name="line">The line, without spaces at its ends.</param>
    /// <param name="arguments">Those of the preview, which hold for what the order does not say.</param>
    /// <param name="order">What it says.</param>
    /// <param name="fault">What is wrong with it.</param>
    public static bool TryRead(string line, PreviewArguments arguments, [NotNullWhen(true)] out PreviewOrder? order, [NotNullWhen(false)] out string? fault)
    {
        (order, fault) = (null, null);
        string[] words = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        int count = words[0] switch { "play" => Math.Min(words.Length - 1, 2), "picture" => 1, "sheet" => 3, _ => 0 };
        string form = words[0] switch
        {
            "play" => "play [FROM [TO]]",
            "picture" => "picture SECOND FILE",
            "sheet" => "sheet FROM TO EVERY FILE",
            "quit" => "quit",
            _ => "",
        };
        if (form.Length == 0)
        {
            fault = $"there is no order '{words[0]}', only play, picture, sheet and quit";
            return false;
        }
        bool hasFile = words[0] is "picture" or "sheet";
        double?[] numbers = [.. words.Skip(1).Take(count).Select(static word => PreviewArguments.Parse(word, 0))];
        if (numbers.Length < count || numbers.Contains(null) || (hasFile ? words.Length < count + 2 : words.Length > count + 1))
        {
            fault = $"the order is '{form}', with seconds from 0 on";
            return false;
        }
        string file = hasFile ? line.Split(' ', count + 2, StringSplitOptions.RemoveEmptyEntries)[^1] : "";
        fault = hasFile && !file.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ? $"'{file}' is no .png file"
            : count > 1 && numbers[1] <= numbers[0] ? "TO is later than FROM"
            : count > 2 && numbers[2] < 0.001 ? "EVERY is a number from 0.001 on"
            : null;
        if (fault is not null)
        {
            return false;
        }
        order = new PreviewOrder(line, words[0] switch
        {
            "play" when count == 0 => arguments with { Mode = PreviewMode.Stand, From = 0, To = null },
            "play" => arguments with { Mode = PreviewMode.Preview, From = numbers[0]!.Value, To = count > 1 ? numbers[1] : null },
            "picture" => arguments with { Mode = PreviewMode.Picture, From = numbers[0]!.Value, To = null, Seconds = [numbers[0]!.Value], LookPath = file },
            "sheet" => arguments with { Mode = PreviewMode.Look, From = numbers[0]!.Value, To = numbers[1], Every = numbers[2]!.Value, LookPath = file },
            _ => null,
        });
        return true;
    }
}
