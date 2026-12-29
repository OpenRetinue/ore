// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Globalization;
using BenchmarkDotNet.Running;
using Ore.Benchmarks;

if (args is ["--parts", var filled, var number])
{
    PartTable.Print(filled, int.Parse(number, CultureInfo.InvariantCulture));
    return;
}

if (args.Contains("--parts"))
{
    PartTable.Print("Battle", 200);
    PartTable.Print("Battle", 600);
    return;
}

if (args is ["--types", var sampled])
{
    TypeTable.Print(sampled);
    return;
}

if (args.Contains("--play"))
{
    PlayTable.Print();
    return;
}

if (args is ["--slowest", .. var scene])
{
    SlowestSteps.Print(scene is [var name, ..] ? name : "Battle", scene is [_, var count] ? int.Parse(count, CultureInfo.InvariantCulture) : scene is [] ? 600 : null);
    return;
}

if (args is ["--times", var timed, var timedPeople, var warmSteps, var timedSteps, .. var seeds])
{
    StepTimes.Print(
        timed,
        int.Parse(timedPeople, CultureInfo.InvariantCulture),
        int.Parse(warmSteps, CultureInfo.InvariantCulture),
        int.Parse(timedSteps, CultureInfo.InvariantCulture),
        seeds is [var many, ..] ? int.Parse(many, CultureInfo.InvariantCulture) : 1);
    return;
}

if (args is ["--soak", .. var soaked])
{
    SoakTable.Print(soaked is [var one, ..] ? one : null, soaked is [_, var minutes] ? int.Parse(minutes, CultureInfo.InvariantCulture) : 60);
    return;
}

if (args is ["--compare", var before, var after, var compared, .. var numbers])
{
    int NumberAt(int index, int otherwise) => index < numbers.Length ? int.Parse(numbers[index], CultureInfo.InvariantCulture) : otherwise;
    CompareTable.Print(before, after, compared, people: NumberAt(0, 100), steps: NumberAt(1, 300), seeds: NumberAt(2, 1), plays: NumberAt(3, 3));
    return;
}

if (args.Contains("--skirmish"))
{
    SkirmishTable.Print();
    return;
}

if (args.Contains("--packs"))
{
    PackTable.Print();
    return;
}

if (args.Contains("--save"))
{
    SaveTable.Print(200, 600);
    return;
}

if (args.Contains("--load-problems"))
{
    LoadTable.PrintProblems();
    return;
}

if (args.Contains("--load"))
{
    LoadTable.Print(3);
    return;
}

BenchmarkSwitcher.FromAssembly(typeof(StepDistributionConfig).Assembly).Run(args);
