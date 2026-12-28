// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.State;

/// <summary>Whether a value in a list is the wanted one, for <see cref="WorldView.TryFindInList"/>.</summary>
/// <typeparam name="T">What the list holds.</typeparam>
/// <typeparam name="TWanted">What is looked for.</typeparam>
/// <param name="value">A value in the list.</param>
/// <param name="wanted">What is looked for.</param>
public delegate bool ListMatch<T, TWanted>(in T value, in TWanted wanted)
    where T : struct;
