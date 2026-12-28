// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Godot;
using Ore.Content;
using GodotFileAccess = Godot.FileAccess;

namespace Ore.Godot;

/// <summary>The files of a project, which an exported game keeps in its pack, as content files. A path is relative to the project folder,
/// such as <c>talks/smith.yarn</c>, and written with slashes. Their text is UTF-8.</summary>
public sealed class GodotContentFiles : IContentFiles
{
    private const string Root = "res://";

    private static readonly UTF8Encoding Strict = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    public bool Exists(string path) => GodotFileAccess.FileExists(Root + path);

    public string ReadText(string path)
    {
        using GodotFileAccess file = GodotFileAccess.Open(Root + path, GodotFileAccess.ModeFlags.Read)
            ?? throw new IOException($"{path}: {GodotFileAccess.GetOpenError()}");
        // GetAsText makes a second string in Godot, which takes many times as long.
        long length = (long)file.GetLength();
        ReadOnlySpan<byte> bytes = file.GetBuffer(length);
        if (bytes.Length != length)
        {
            throw new IOException($"{path}: {file.GetError()}");
        }
        try
        {
            return Strict.GetString(bytes.StartsWith(Encoding.UTF8.Preamble) ? bytes[Encoding.UTF8.Preamble.Length..] : bytes);
        }
        catch (DecoderFallbackException error)
        {
            throw new IOException($"{path} is not UTF-8.", error);
        }
    }

    public IEnumerable<string> List(string folder)
    {
        string prefix = folder.Length == 0 ? "" : folder.TrimEnd('/') + "/";
        if (!DirAccess.DirExistsAbsolute(Root + prefix))
        {
            yield break;
        }
        foreach (string name in DirAccess.GetFilesAt(Root + prefix) ?? [])
        {
            yield return prefix + name;
        }
        foreach (string directory in DirAccess.GetDirectoriesAt(Root + prefix) ?? [])
        {
            foreach (string path in List(prefix + directory))
            {
                yield return path;
            }
        }
    }
}
