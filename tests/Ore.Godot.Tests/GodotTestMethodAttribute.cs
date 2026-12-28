// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Runtime.CompilerServices;
using Godot;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Ore.Godot.Tests;

/// <summary>A test that runs on Godot's main thread, which most of Godot's API requires.</summary>
[AttributeUsage(AttributeTargets.Method)]
internal sealed class GodotTestMethodAttribute(
    [CallerFilePath] string callerFilePath = "",
    [CallerLineNumber] int callerLineNumber = -1) : TestMethodAttribute(callerFilePath, callerLineNumber)
{
    public override Task<TestResult[]> ExecuteAsync(ITestMethod testMethod)
    {
        var completion = new TaskCompletionSource<TestResult[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        Dispatcher.SynchronizationContext.Post(_ => RunAsync(testMethod, completion), null);
        return completion.Task;
    }

    private static async void RunAsync(ITestMethod testMethod, TaskCompletionSource<TestResult[]> completion)
    {
        try
        {
            completion.SetResult([await testMethod.InvokeAsync(null)]);
        }
        catch (Exception exception)
        {
            completion.SetException(exception);
        }
    }
}
