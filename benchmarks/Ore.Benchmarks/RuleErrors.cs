// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation;
using Ore.Simulation.Rules;

namespace Ore.Benchmarks;

/// <summary>Gathers the rules that failed while a table was made. The world forgets them with each step, and what is measured while a rule fails says nothing about one that works.</summary>
internal sealed class RuleErrors
{
    private const int MostRows = 10;

    private readonly Dictionary<string, Told> _told = [];

    private sealed class Told(string play, int step)
    {
        public string FirstPlay { get; } = play;

        public int FirstStep { get; } = step;

        public HashSet<string> Plays { get; } = [];

        public int Count { get; set; }
    }

    /// <summary>Call it after each step, outside of what is timed. It makes no garbage as long as no rule fails.</summary>
    /// <param name="play">Which play of the table it is, such as "seed 2".</param>
    /// <param name="step">The step since the play began, the ones before the measurement included.</param>
    public void Note(World world, string play, int step)
    {
        for (int index = 0; index < world.Errors.Count; index++)
        {
            RuleError error = world.Errors[index];
            string message = $"{error.Name}: {error.Exception.GetType().Name}: {error.Exception.Message}";
            if (!_told.TryGetValue(message, out Told? told))
            {
                _told[message] = told = new(play, step);
            }
            told.Plays.Add(play);
            told.Count++;
        }
    }

    /// <summary>Ends the table with the different errors, the most frequent first, and lets the program end with exit code 1. Without errors it does nothing.</summary>
    public void Print()
    {
        if (_told.Count == 0)
        {
            return;
        }
        Environment.ExitCode = 1;
        Console.WriteLine($"RULES FAILED {_told.Values.Sum(static told => told.Count)} times, so the numbers above say nothing:");
        foreach ((string message, Told told) in _told.OrderByDescending(static one => one.Value.Count).Take(MostRows))
        {
            Console.WriteLine($"  {told.Count} times (plays: {told.Plays.Count}), first in step {told.FirstStep} of {told.FirstPlay}: {message}");
        }
        if (_told.Count > MostRows)
        {
            Console.WriteLine($"  and {_told.Count - MostRows} other messages");
        }
    }
}
