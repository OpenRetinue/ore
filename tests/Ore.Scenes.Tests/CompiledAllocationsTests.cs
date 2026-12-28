// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using AsmResolver.DotNet;

namespace Ore.Scenes.Tests;

[TestClass]
public sealed class CompiledAllocationsTests
{
    private const string KnownFile = "KnownAllocations.txt";

    public TestContext TestContext { get; set; } = null!;

    /// <summary>The list only shrinks: a new place fails, and so does a line that is no longer true.</summary>
    [TestMethod]
    public void MarkedCodeAllocatesOnlyWhereItIsKnownTo()
    {
        RuntimeContext context = CreateContext();
        List<string> found = [];
        foreach (string file in Directory.GetFiles(AppContext.BaseDirectory, "Ore.*.dll").Where(static file => !file.EndsWith("Tests.dll", StringComparison.Ordinal)))
        {
            found.AddRange(CompiledAllocations.FindIn(context.LoadAssembly(file).ManifestModule!));
        }
        string[] known = File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, KnownFile));
        string[] added = [.. CountedLines(found).Except(known).Order(StringComparer.Ordinal)], gone = [.. known.Except(CountedLines(found))];
        TestContext.WriteLine($"{found.Count} places");

        Assert.IsEmpty(added, "This code is marked NoAllocation and allocates:\n" + string.Join("\n", added));
        Assert.IsEmpty(gone, $"These no longer allocate, so take them out of {KnownFile}:\n" + string.Join("\n", gone));
    }

    [TestMethod]
    public void WhatIsEasilyMissedIsFoundAndWhatIsMadeOnceIsNot()
    {
        string samples = typeof(Samples).FullName!;
        string[] found =
        [
            .. CompiledAllocations.FindIn(CreateContext().LoadAssembly(typeof(Samples).Assembly.Location).ManifestModule!)
                .Where(place => place.StartsWith(samples, StringComparison.Ordinal)).Select(place => place[(samples.Length + 1)..]).Order(StringComparer.Ordinal),
        ];

        Assert.AreSequenceEqual(
            [
                ".ctor: new Object",
                "BoxATypeParameter: boxed type parameter",
                "BoxATypeParameterAsAnother: boxed type parameter",
                "MakeATypeParameter: new of a type parameter",
                "OfTwo: new Object",
                "Ore.Scenes.Tests.CompiledAllocationsTests.IMarked<System.Int32>.Run: new Object",
                "ReplaceWhatIsKept: new Object",
                "WalkAClass: enumerator of Steps",
                "WalkByHand: enumerator of Samples",
            ],
            found);
    }

    private static RuntimeContext CreateContext() => new(
        DotNetRuntimeInfo.NetCoreApp(Environment.Version),
        PathAssemblyResolver.FromSearchDirectories([AppContext.BaseDirectory, Path.GetDirectoryName(typeof(object).Assembly.Location)!]));

    private static IEnumerable<string> CountedLines(IEnumerable<string> places) => places.GroupBy(static place => place).Select(static same => same.Count() == 1 ? same.Key : $"{same.Key} ({same.Count()} times)");

    // The check finds the mark by its name.
    [AttributeUsage(AttributeTargets.Constructor | AttributeTargets.Method)]
    private sealed class NoAllocation : Attribute;

    private interface IMarked<T>
    {
        [NoAllocation]
        object Run(T value);
    }

    private sealed class Steps
    {
        public int Current { get; private set; }

        public Steps GetEnumerator() => this;

        public bool MoveNext() => ++Current < 2;
    }

    private sealed class Samples : IMarked<int>
    {
        private static object? _kept;
        private static object? _once;

        [NoAllocation]
        public Samples() => Made = new object();

        public object Made { get; }

        [NoAllocation]
        public static object? BoxATypeParameter<T>(T value) => value;

        [NoAllocation]
        public static IDisposable? BoxATypeParameterAsAnother<T>(T value) => value as IDisposable;

        [NoAllocation]
        public static T MakeATypeParameter<T>()
            where T : class, new() => new T();

        public static Func<object> OfTwo() => static () => new object();

        [NoAllocation]
        public static Func<object> OfTwo(int count) => count > 0 ? static () => new object() : OfTwo();

        [NoAllocation]
        public static object ReplaceWhatIsKept()
        {
            _kept = new object();
            return _kept;
        }

        [NoAllocation]
        public static void WalkAClass(Steps steps)
        {
            foreach (int step in steps)
            {
                _ = step;
            }
        }

        [NoAllocation]
        public static bool WalkByHand() => Each().MoveNext();

        object IMarked<int>.Run(int value) => new object();

        [NoAllocation]
        public static object MakeOnce() => _once ??= new object();

        [NoAllocation]
        public static object PassAClass<T>(T value)
            where T : class => value;

        [NoAllocation]
        public static bool AskATypeParameter<T>(T value) => value is null or IDisposable;

        [NoAllocation]
        public static Func<object> OfAMethod() => MakeOnce;

        private static IEnumerator<int> Each()
        {
            yield return 1;
        }
    }
}
