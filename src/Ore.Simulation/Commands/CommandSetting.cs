// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Content;
using Ore.Simulation.State;

namespace Ore.Simulation.Commands;

/// <summary>What an ability or a rule gives to a command beside its roles.</summary>
internal sealed record CommandSetting
{
    /// <summary>For a command that is given nothing.</summary>
    public static CommandSetting None { get; } = new();

    /// <summary>Where the ability was aimed, or where its shot ended.</summary>
    public Vector3 Point { get; init; }

    /// <summary>The middle of the area that the command is in, if it is in one.</summary>
    public Vector3? Middle { get; init; }

    /// <summary>As <see cref="CommandCall.Share"/>.</summary>
    public float Share { get; init; } = 1;

    /// <inheritdoc cref="CommandCall.Source"/>
    public EntityId Source { get; init; }

    /// <inheritdoc cref="CommandCall.User"/>
    public EntityId User { get; init; }

    /// <inheritdoc cref="CommandCall.Ability"/>
    public DefinitionId Ability { get; init; }

    /// <inheritdoc cref="CommandCall.IsReaction"/>
    public bool IsReaction { get; init; }

    /// <inheritdoc cref="CommandCall.SecondsToEffect"/>
    public float? SecondsToEffect { get; init; }

    /// <summary>The formulas that were worked out before, by the names of their parameters, with null for one that gave no number.</summary>
    public IReadOnlyDictionary<string, float?>? Kept { get; init; }
}

/// <summary>The places that content can name where a command is given.</summary>
internal enum CommandPlaces
{
    None,

    /// <summary><see cref="PlaceName.Point"/>.</summary>
    Point,

    /// <summary><see cref="PlaceName.Point"/> and <see cref="PlaceName.Middle"/>.</summary>
    PointAndMiddle,

    /// <summary>Where somebody was at a moment, see <see cref="PlaceForms.Moment"/>.</summary>
    Moment,
}

/// <summary>A place that content names in place of a role. Nothing in a level can have such a name.</summary>
internal sealed record PlaceName(string Name)
{
    public const string Point = "point";
    public const string Middle = "middle";

    public static bool TryRead(string text, out PlaceName? name)
    {
        name = text is Point or Middle ? new(text) : null;
        return name is not null;
    }

    /// <summary>Why it is not known, or null.</summary>
    public string? FindFault(CommandPlaces known) =>
        Name == Middle ? known == CommandPlaces.PointAndMiddle ? null : $"'{Middle}' is known only in the 'do' of an area."
            : known is CommandPlaces.None or CommandPlaces.Moment ? $"'{Point}' is known only in an ability."
            : null;
}
