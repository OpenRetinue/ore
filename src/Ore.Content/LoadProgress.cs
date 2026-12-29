// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Content;

/// <summary>How far the loading of a game is. The parts of a stage, and the stages, take different times in each game, so this says nothing of the time that is
/// left.</summary>
/// <param name="Stage">What is being done.</param>
/// <param name="Done">How many parts of the stage are done, from 0 to <paramref name="Of"/>.</param>
/// <param name="Of">How many there are, such as the folders that the game reads. A game that has nothing for a stage has 0.</param>
public readonly record struct LoadProgress(LoadStage Stage, int Done, int Of)
{
    /// <summary>What the part is called that was done last, or null at the beginning of a stage: the folder or file of a kind of definition, the type of names that formulas can ask for, <c>references</c> for what definitions say of each other, or the class that
    /// added a last step. The parts are told in one order, whichever was done first.</summary>
    public string? Part { get; init; }

    /// <summary>How long <see cref="Part"/> took. In <see cref="LoadStage.Read"/> several parts are read at once and wait for each other, so together they can take longer than the stage.</summary>
    public TimeSpan PartTook { get; init; }

    /// <summary>What the stage has taken until now, on all threads.</summary>
    public LoadCost Took { get; init; }

    /// <summary>What of <see cref="Took"/> went to the checks and last steps of the game and the faults that its rules look for, with all that these call. In
    /// <see cref="LoadStage.Check"/> several threads call the checks at once. The time is the sum of what each spent in them, so it can be longer than that of <see cref="Took"/>.</summary>
    public LoadCost InGame { get; init; }

    /// <summary>The done part of the stage, from 0 to 1.</summary>
    public float Share => Of == 0 ? 1 : (float)Done / Of;
}
