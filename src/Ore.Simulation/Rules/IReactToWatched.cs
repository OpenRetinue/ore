// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <summary>Reacts to what happened to something that the rule watches, as <see cref="RuleContext.Watch"/> says. It is called once
/// for each one watched that it happened to, after everyone who takes part was told.</summary>
/// <typeparam name="TEvent">The event.</typeparam>
public interface IReactToWatched<TEvent>
    where TEvent : struct
{
    /// <summary>Does what the rule does about it, once for each one watched that it happened to.</summary>
    void ReactToWatched(RuleContext rule, EntityId watched, in TEvent happened);
}

/// <summary>Reacts to what something that the rule watches did, or to what happened in it.</summary>
/// <typeparam name="TEvent">The event.</typeparam>
/// <typeparam name="TRole">The part that the one watched had in it.</typeparam>
public interface IReactToWatched<TEvent, TRole>
    where TEvent : struct
    where TRole : struct, IRole
{
    /// <summary>Does what the rule does about it, once for each one watched that had this part in it.</summary>
    void ReactToWatched(RuleContext rule, EntityId watched, in TEvent happened, TRole role);
}
