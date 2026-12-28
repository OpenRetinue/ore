// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;

namespace Ore.Godot;

/// <summary>The files of one save, such as the party and a file for each world, written so that a crash or a full disk leaves the save
/// before it whole. Changed files are written under new names and flushed. Then the manifest, which names the files that belong
/// together and their hashes, takes the place of the old one in one move. One save before the last is kept, for when the last is damaged later.</summary>
/// <remarks>A file that did not change belongs to both saves, so damage to it is damage to both. Files of others in the folder stay. It does not lock anything: write one save at a time, and do not read meanwhile.</remarks>
/// <param name="path">The folder, as a path of the system. It is made by the first save. A path of Godot, such as <c>user://</c>, goes through
/// <c>ProjectSettings.GlobalizePath</c> first.</param>
public sealed class SaveFolder(string path)
{
    private const string ManifestFile = "save.json";
    private const string PreviousFile = "save.previous.json";

    private static readonly JsonSerializerOptions Complete = new() { RespectNullableAnnotations = true, RespectRequiredConstructorParameters = true };

    /// <summary>Whether a save has been finished here.</summary>
    public bool Exists => File.Exists(Path.Combine(path, ManifestFile));

    /// <summary>Writes the files that changed. The others stay as the last save left them.</summary>
    /// <param name="changed">The content by the name of the file.</param>
    /// <param name="check">Reads the new content back and throws if a load would refuse it. Nothing is written then.</param>
    /// <exception cref="ArgumentException">A name is no name of a file, or that of a manifest, <c>save.json</c> or <c>save.previous.json</c>.</exception>
    /// <exception cref="InvalidDataException">The manifest of the save before is damaged, so that nobody knows which files belong to it. Nothing is written.</exception>
    public void Write(IReadOnlyDictionary<string, byte[]> changed, Action<string, byte[]>? check = null)
    {
        ArgumentNullException.ThrowIfNull(changed);
        foreach ((string name, byte[] content) in changed)
        {
            if (name.Length == 0 || Path.GetFileName(name) != name)
            {
                throw new ArgumentException($"'{name}' is no name of a file.", nameof(changed));
            }
            if (string.Equals(name, ManifestFile, StringComparison.OrdinalIgnoreCase) || string.Equals(name, PreviousFile, StringComparison.OrdinalIgnoreCase))
            {
                throw new ArgumentException($"'{name}' is the name of a manifest.", nameof(changed));
            }
            check?.Invoke(name, content);
        }
        Directory.CreateDirectory(path);
        Manifest? last = ReadManifest(ManifestFile);
        // If the last one was lost, the one before it stays, and no file may take the name of one of its files.
        Manifest? before = last ?? ReadManifest(PreviousFile);
        Dictionary<string, SavedFile> files = new(last?.Files ?? []);
        int number = (before?.Number ?? 0) + 1;
        foreach ((string name, byte[] content) in changed)
        {
            string file = $"{name}.{number}";
            WriteToDisk(file, content);
            files[name] = new SavedFile(file, Hash(content));
        }
        string manifest = $"{ManifestFile}.{number}", previous = $"{PreviousFile}.{number}";
        WriteToDisk(manifest, JsonSerializer.SerializeToUtf8Bytes(new Manifest(number, files)));
        if (last is not null)
        {
            WriteToDisk(previous, JsonSerializer.SerializeToUtf8Bytes(last));
        }
        // In this order, both manifests name a whole save also between the two moves.
        File.Move(Path.Combine(path, manifest), Path.Combine(path, ManifestFile), overwrite: true);
        if (last is not null)
        {
            File.Move(Path.Combine(path, previous), Path.Combine(path, PreviousFile), overwrite: true);
        }
        DeleteOthers([.. files, .. before?.Files ?? []]);
    }

    /// <summary>Reads a file of the last finished save.</summary>
    /// <returns>The content, or null if the save has no such file or none has been finished.</returns>
    /// <exception cref="InvalidDataException">The save is damaged.</exception>
    public byte[]? Read(string name) => Read(ManifestFile, name);

    /// <summary>Reads a file of the save before the last, such as when <see cref="Read(string)"/> says that the last is damaged and the player wants to go back.</summary>
    /// <remarks><see cref="Write"/> goes on from the last save, not from this one. To play on from here, write every file, to another folder if the manifest of the last save is damaged.</remarks>
    /// <returns>The content, or null if that save has no such file or there is none.</returns>
    /// <exception cref="InvalidDataException">That save is damaged too.</exception>
    public byte[]? ReadPrevious(string name) => Read(PreviousFile, name);

    private byte[]? Read(string manifest, string name)
    {
        if (ReadManifest(manifest)?.Files.TryGetValue(name, out SavedFile? saved) != true)
        {
            return null;
        }
        string file = Path.Combine(path, Path.GetFileName(saved!.File));
        byte[] content = File.Exists(file) ? File.ReadAllBytes(file) : throw new InvalidDataException($"The save in {path} has lost '{name}'.");
        return Hash(content) == saved.Sha256 ? content : throw new InvalidDataException($"'{name}' of the save in {path} is damaged.");
    }

    private Manifest? ReadManifest(string manifestFile)
    {
        string full = Path.Combine(path, manifestFile);
        if (!File.Exists(full))
        {
            return null;
        }
        try
        {
            // The options do not look at the values of a dictionary.
            return JsonSerializer.Deserialize<Manifest>(File.ReadAllBytes(full), Complete) is { } manifest && !manifest.Files.ContainsValue(null!)
                ? manifest : throw new InvalidDataException($"The {manifestFile} in {path} is incomplete.");
        }
        catch (JsonException damaged)
        {
            throw new InvalidDataException($"The save in {path} has no readable {manifestFile}.", damaged);
        }
    }

    private void WriteToDisk(string file, byte[] content)
    {
        // A save that broke off may have left a file of this name.
        using FileStream stream = new(Path.Combine(path, file), FileMode.Create, FileAccess.Write, FileShare.None);
        stream.Write(content);
        stream.Flush(flushToDisk: true);
    }

    private void DeleteOthers(IReadOnlyList<KeyValuePair<string, SavedFile>> files)
    {
        HashSet<string> kept = [.. files.Select(static file => file.Value.File)], names = [ManifestFile, PreviousFile, .. files.Select(static file => file.Key)];
        foreach (string file in Directory.EnumerateFiles(path).Where(file => !kept.Contains(Path.GetFileName(file)) && IsOfSave(Path.GetFileName(file), names)))
        {
            try
            {
                File.Delete(file);
            }
            catch (Exception held) when (held is IOException or UnauthorizedAccessException)
            {
                // The save is finished, and the next one tries again.
            }
        }
    }

    // The number at the end tells them from the manifests and from files of others.
    private static bool IsOfSave(string file, HashSet<string> names)
    {
        int dot = file.LastIndexOf('.');
        return dot > 0 && int.TryParse(file.AsSpan(dot + 1), NumberStyles.None, CultureInfo.InvariantCulture, out _) && names.Contains(file[..dot]);
    }

    private static string Hash(byte[] content) => Convert.ToHexString(SHA256.HashData(content));

    private sealed record Manifest(int Number, Dictionary<string, SavedFile> Files);

    private sealed record SavedFile(string File, string Sha256);
}
