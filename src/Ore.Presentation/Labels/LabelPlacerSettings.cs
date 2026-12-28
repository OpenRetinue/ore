// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


namespace Ore.Presentation.Labels;

/// <summary>How a <see cref="LabelPlacer"/> places.</summary>
public sealed record LabelPlacerSettings
{
    /// <summary>How many boxes are shown at most.</summary>
    public int MostShown { get; init; } = 40;

    /// <summary>How far a box may be from its anchor, in heights of the box.</summary>
    public float MostDistance { get; init; } = 6;

    /// <summary>The pixels between two boxes when one is placed beside the other. They may come closer while the camera moves.</summary>
    public float Gap { get; init; } = 2;

    /// <summary>How long a better place has to be free until a box goes there, and how long one that is not shown has to come before one that is until it
    /// takes its place at <see cref="MostShown"/>.</summary>
    public float SettleSeconds { get; init; } = 0.3f;

    /// <summary>How long a box takes to its new place. At 0 it is there at once.</summary>
    public float GlideSeconds { get; init; } = 0.15f;
}
