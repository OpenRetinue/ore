// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Content;

/// <summary>A value that has a meaning only in a game that runs or in its save, such as the name of an actor, or a record that only the game
/// makes. A <see cref="ContentReader"/> refuses it in content.</summary>
public interface IOnlyInPlay;
