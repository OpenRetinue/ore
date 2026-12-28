// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

#nullable enable

using System;
using System.Globalization;
using System.IO;
using Godot;

namespace Ore.Godot;

/// <summary>Takes what is played before the first second out of a film. Godot's movie maker writes from the first frame of the game on: of pictures those of the lead are deleted while it
/// goes on, and for a film in one file, which is finished only after the game has ended, there is a command that cuts it.</summary>
/// <param name="path">Where the movie maker writes.</param>
internal sealed class LeadRemover(string path)
{
    private readonly string _path = ScenePreview.Locate(path);
    private double _framesPerSecond;
    private ulong? _first;
    private ulong _deleted;

    private bool WritesPictures => Path.GetExtension(_path).Equals(".png", StringComparison.OrdinalIgnoreCase);

    /// <summary>The second of the film that is drawn now, without the lead. Whoever asks has come to its first second.</summary>
    public double? Second
    {
        get
        {
            // The number of a picture is that of its frame.
            _first ??= Engine.GetProcessFrames();
            return _framesPerSecond > 0 ? (Engine.GetProcessFrames() - _first.Value) / _framesPerSecond : 0;
        }
    }

    /// <summary>Call it in each frame.</summary>
    /// <param name="hasBegun">Whether the first second has come.</param>
    /// <param name="secondsOfFrame">How long the frame lasts in the film.</param>
    public void Follow(bool hasBegun, double secondsOfFrame)
    {
        _framesPerSecond = secondsOfFrame > 0 ? Math.Round(1 / secondsOfFrame) : _framesPerSecond;
        if (hasBegun)
        {
            _ = Second;
        }
        ulong end = _first ?? Engine.GetProcessFrames();
        // The picture of the last frame is complete.
        for (; WritesPictures && _deleted < end && _deleted < Engine.GetProcessFrames(); _deleted++)
        {
            File.Delete($"{WithoutExtension}{_deleted:D8}.png");
        }
    }

    /// <summary>The command that leaves out the lead and what comes from this frame on, or null if the film never began.</summary>
    public string? FindCut()
    {
        if (_first is not { } first || Second is not > 0)
        {
            return null;
        }
        string start = Format(first / _framesPerSecond), length = Format(Second.Value);
        return WritesPictures
            ? $"ffmpeg -framerate {_framesPerSecond} -start_number {first} -i \"{WithoutExtension}%08d.png\" -ss {start} -i \"{WithoutExtension}.wav\" -t {length} -pix_fmt yuv420p \"{WithoutExtension}.mp4\""
            : Path.GetExtension(_path).Equals(".avi", StringComparison.OrdinalIgnoreCase)
                // Each picture stands for itself, so nothing is encoded again.
                ? $"ffmpeg -ss {start} -i \"{_path}\" -t {length} -c copy \"{WithoutExtension}-cut.avi\""
                // The Theora encoder of ffmpeg leaves out pictures.
                : $"ffmpeg -ss {start} -i \"{_path}\" -t {length} \"{WithoutExtension}-cut.mp4\"";
    }

    private static string Format(double seconds) => seconds.ToString("0.######", CultureInfo.InvariantCulture);

    private string WithoutExtension => Path.ChangeExtension(_path, null);
}
