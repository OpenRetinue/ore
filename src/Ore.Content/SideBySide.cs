// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Runtime.ExceptionServices;

namespace Ore.Content;

/// <summary>Works on many parts of the content at once. The answers have the order of the parts, so nothing depends on which thread is done first.</summary>
internal static class SideBySide
{
    /// <summary>The parts that are worth several threads. Fewer are done before other threads have begun.</summary>
    public const int Least = 32;

    /// <summary>Works on each part, on several threads if there are many.</summary>
    /// <param name="parts">The parts.</param>
    /// <param name="work">Gives the answer for one. If it throws for several, the exception for the first of them is thrown.</param>
    public static TResult[] Select<T, TResult>(IReadOnlyList<T> parts, Func<T, TResult> work)
    {
        TResult[] results = new TResult[parts.Count];
        if (parts.Count < Least)
        {
            for (int index = 0; index < results.Length; index++)
            {
                results[index] = work(parts[index]);
            }
            return results;
        }
        // By itself, since it often fills what all others ask, and they would each work that out.
        results[0] = work(parts[0]);
        Lock failing = new();
        (int Index, ExceptionDispatchInfo Error)? first = null;
#pragma warning disable RS0030 // Content loads before any step, and each index is written once and read in order afterwards.
        Parallel.For(1, results.Length, (index, state) =>
        {
            try
            {
                results[index] = work(parts[index]);
            }
            catch (Exception error)
            {
                // Those before it are still done, and one of them can fail too.
                state.Break();
                lock (failing)
                {
                    if (first is null || index < first.Value.Index)
                    {
                        first = (index, ExceptionDispatchInfo.Capture(error));
                    }
                }
            }
        });
#pragma warning restore RS0030
        first?.Error.Throw();
        return results;
    }

    /// <summary>For a loop that keeps something for each of its threads: one thread for few parts.</summary>
    public static ParallelOptions ThreadsFor(int parts) => new() { MaxDegreeOfParallelism = parts < Least ? 1 : -1 };

    /// <summary>Begins the work on each part on another thread, for parts that differ much in how long they take. The work may not throw.</summary>
    /// <param name="parts">The parts.</param>
    /// <param name="work">Gives the answer for one.</param>
    /// <param name="inTurn">Whether to do it all at once on this thread instead, since it is little.</param>
    public static Task<TResult>[] Begin<T, TResult>(IReadOnlyList<T> parts, Func<T, TResult> work, bool inTurn)
    {
        if (inTurn)
        {
            return [.. parts.Select(part => Task.FromResult(work(part)))];
        }
#pragma warning disable RS0030 // Content loads before any step, and whoever begins it reads the answers in the order of the parts.
        return [.. parts.Select(part => Task.Run(() => work(part)))];
#pragma warning restore RS0030
    }
}
