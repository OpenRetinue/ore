// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation;

namespace Ore.Scenes.Tests;

/// <summary>Steps of a scene in which no rule may fail. The world forgets its errors with the next step, so they are looked at after each.</summary>
internal static class SceneSteps
{
    public static void StepWithoutErrors(this World world)
    {
        world.Step();
        if (world.DescribeErrors() is string errors)
        {
            Assert.Fail(errors);
        }
    }

    /// <returns>The step and what failed in it, or null when nothing did.</returns>
    public static string? DescribeErrors(this World world) => world.Errors.Count == 0
        ? null
        : $"{world.Errors.Count} rules failed in step {world.Tick}:\n" + string.Join("\n", world.Errors.Take(5).Select(static error => $"{error.Name}: {error.Exception}"));
}
