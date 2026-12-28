// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Navigation;

/// <summary>
/// A kind of walker, which a navigator is told of before the first question that names it. See
/// <see cref="INavigator.AddAgentType"/>.
/// </summary>
public sealed record NavigationAgentType
{
    /// <summary>In metres.</summary>
    public required float Radius { get; init; }

    /// <summary>In metres.</summary>
    public required float Height { get; init; }

    /// <summary>The layers of ground that it may stand on, one bit for each. One shared layer is enough.</summary>
    public required uint StandingLayers { get; init; }

    /// <summary>The layers of ground that its paths may cross, one bit for each. One shared layer is enough.</summary>
    public required uint PathLayers { get; init; }
}
