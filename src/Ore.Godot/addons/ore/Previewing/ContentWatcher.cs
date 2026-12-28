// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Godot;
using Timer = System.Threading.Timer;

namespace Ore.Godot;

/// <summary>Tells when content files, and scripts, scenes and shaders of Godot, in some folders have changed and nothing more has come for a moment, since an editor writes a file in several steps.</summary>
internal sealed class ContentWatcher : IDisposable
{
    private static readonly TimeSpan Quiet = TimeSpan.FromSeconds(0.2);

    private static readonly string[] Content = [".json", ".yarn"];

    // Godot keeps these in its cache, so a new load of the game's scene shows the old ones.
    private static readonly string[] Cached = [".gd", ".tscn", ".gdshader", ".gdshaderinc"];

    private static readonly EnumerationOptions Everywhere = new()
    {
        RecurseSubdirectories = true,
        AttributesToSkip = FileAttributes.Hidden | FileAttributes.System | FileAttributes.ReparsePoint,
    };

    private readonly FileSystemWatcher[] _folders;
    private readonly Timer _quiet;
    private readonly HashSet<string> _tried = [];
    // As they were at the last try, and when the game has taken them last.
    private Dictionary<string, DateTime> _known;
    private Dictionary<string, DateTime> _taken;
    private volatile bool _isQuiet;

    private ContentWatcher(IEnumerable<string> folders)
    {
        _quiet = new Timer(_ => _isQuiet = true);
        _folders = [.. folders.Select(Watch)];
        _taken = _known = FindFiles();
    }

    private FileSystemWatcher Watch(string folder)
    {
        FileSystemWatcher files = new(folder)
        {
            IncludeSubdirectories = true,
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite,
        };
        foreach (string kind in Content.Concat(Cached))
        {
            files.Filters.Add("*" + kind);
        }
        files.Changed += (_, change) => Note(change);
        files.Created += (_, change) => Note(change);
        files.Deleted += (_, change) => Note(change);
        files.Renamed += (_, change) => Note(change);
        files.EnableRaisingEvents = true;
        return files;
    }

    /// <summary>Watches the project and further folders, without those that are not there, such as the project of an exported game, whose files are in its pack. Gives null if none is.</summary>
    public static ContentWatcher? TryMake(IEnumerable<string> furtherFolders)
    {
        string[] folders = [.. furtherFolders.Select(ScenePreview.Locate).Prepend(ProjectSettings.GlobalizePath("res://")).Where(Directory.Exists)];
        return folders.Length > 0 ? new ContentWatcher(folders) : null;
    }

    /// <summary>Whether a change of a script, a scene or a shader counts, which only a game that can exchange them shows.</summary>
    public bool CountsCached { get; set; }

    /// <summary>Call it before the content is loaded: what is there now counts as known.</summary>
    public void Remember() => _known = FindFiles();

    /// <summary>Call it once the game has taken what is known.</summary>
    public void Accept()
    {
        _taken = _known;
        _tried.Clear();
    }

    /// <summary>Call it when the scene of the game is loaded again, which takes the content alone.</summary>
    public void AcceptContent()
    {
        _taken = new(_known.Where(static file => !IsCached(file.Key)).Concat(_taken.Where(static file => IsCached(file.Key))));
        _tried.RemoveWhere(static file => !IsCached(file));
    }

    /// <summary>Finds what differs between what is known and what the game has taken. A file of a try that failed is among it also if it is as before, since the game may have taken it.</summary>
    public ContentChanges FindChanges()
    {
        ContentChanges changes = new(
            [.. _known.Where(file => _taken.TryGetValue(file.Key, out DateTime written) && (written != file.Value || _tried.Contains(file.Key))).Select(static file => file.Key).Order(StringComparer.Ordinal)],
            [.. _known.Keys.Where(file => !_taken.ContainsKey(file)).Order(StringComparer.Ordinal)],
            [.. _taken.Keys.Union(_tried).Where(file => !_known.ContainsKey(file)).Order(StringComparer.Ordinal)]);
        _tried.UnionWith([.. changes.Changed, .. changes.Added, .. changes.Removed]);
        return changes;
    }

    /// <summary>Whether the files are others than at the last <see cref="Remember"/>, also before a change was told.</summary>
    public bool HasChanged()
    {
        Dictionary<string, DateTime> now = FindFiles();
        return now.Keys.Union(_known.Keys).Any(file => (CountsCached || !IsCached(file))
            && !(now.TryGetValue(file, out DateTime written) && _known.TryGetValue(file, out DateTime before) && written == before));
    }

    /// <summary>Whether a change was told since the last call that is not known yet.</summary>
    public bool TakeChange()
    {
        if (!_isQuiet)
        {
            return false;
        }
        _isQuiet = false;
        return HasChanged();
    }

    public void Dispose()
    {
        foreach (FileSystemWatcher files in _folders)
        {
            files.Dispose();
        }
        _quiet.Dispose();
    }

    private Dictionary<string, DateTime> FindFiles() => _folders
        .SelectMany(static folder => new DirectoryInfo(folder.Path).EnumerateFiles("*", Everywhere))
        .Where(static file => Content.Contains(file.Extension) || Cached.Contains(file.Extension))
        .DistinctBy(static file => file.FullName)
        .ToDictionary(static file => file.FullName, static file => file.LastWriteTimeUtc);

    private static bool IsCached(string file) => Cached.Contains(Path.GetExtension(file));

    // Godot writes to its own folder while the game runs.
    private void Note(FileSystemEventArgs change)
    {
        if (change.Name?.StartsWith('.') == false)
        {
            _quiet.Change(Quiet, Timeout.InfiniteTimeSpan);
        }
    }
}
