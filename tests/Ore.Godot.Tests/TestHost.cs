// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


#nullable enable

using Godot;
using Microsoft.Testing.Platform.Builder;
using Microsoft.VisualStudio.TestTools.UnitTesting;

[assembly: DoNotParallelize]

namespace Ore.Godot.Tests;

/// <summary>Runs this assembly's tests inside Godot and quits with the exit code of the test run, or with a failure if Godot logged an
/// exception meanwhile.</summary>
public sealed partial class TestHost : Node
{
    private const int HostFailed = 1;

    /// <summary>The folder for the files of the tests, of its own for each run, since two can go side by side. It is deleted at the end.</summary>
    internal static string Folder { get; } = $"user://tests-{OS.GetProcessId()}/";

    /// <summary>Finds what Godot logs during the tests. A test that makes Godot log an exception on purpose takes it from here.</summary>
    internal static LoggedExceptions Exceptions { get; } = new();

    public override async void _Ready()
    {
        var exitCode = HostFailed;
        AddChild(Exceptions);
        try
        {
            var builder = await TestApplication.CreateBuilderAsync(OS.GetCmdlineUserArgs());
            builder.AddMSTest(() => [typeof(TestHost).Assembly]);
            using var application = await builder.BuildAsync();
            exitCode = await application.RunAsync();
            GC.Collect();
            GC.WaitForPendingFinalizers();
            foreach (var found in Exceptions.Found)
            {
                GD.PrintErr($"Godot logged an exception during the tests: {found}");
                exitCode = HostFailed;
            }
        }
        finally
        {
            string folder = ProjectSettings.GlobalizePath(Folder);
            if (System.IO.Directory.Exists(folder))
            {
                System.IO.Directory.Delete(folder, recursive: true);
            }
            GetTree().Quit(exitCode);
        }
    }
}
