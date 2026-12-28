// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

#nullable enable

using System;

namespace Ore.Godot;

/// <summary>A step that ran while Godot drew, see <see cref="WorldHost.StepsWhileDrawing"/>.</summary>
/// <param name="Taken">How long the step took on its thread.</param>
/// <param name="Waited">How long the main thread waited for it, in its tick and where the game used the world before.</param>
public readonly record struct DrawnStep(TimeSpan Taken, TimeSpan Waited);
