// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Simulation.Commands;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;

namespace Ore.Simulation.Things;

/// <summary>The setup call for sounds that content asks for.</summary>
public static class SoundRules
{
    /// <summary>Adds the command <c>play_sound {sound} {at} {volume} {pitch}</c>, which tells <see cref="SoundPlayed"/>. Without <c>at</c> the sound has no place.</summary>
    /// <exception cref="ArgumentException">It is added already.</exception>
    public static void AddSounds(this GameSetup setup)
    {
        ArgumentNullException.ThrowIfNull(setup);
        TellOperation<SoundPlayed> played = new(static sound => sound.At);
        setup.Rules.AddOperation("things:sound", played);
        setup.Commands.Add("play_sound", [
            CommandParameter.Text("sound"), CommandParameter.Place("at").AsOptional(),
            CommandParameter.Range("volume", isAboveZero: false).AsOptional(), CommandParameter.Range("pitch", isAboveZero: true).AsOptional(),
        ], played, static call =>
        {
            bool isPoint = call.TryGetPoint("at", out Vector3 point);
            return new SoundPlayed(isPoint || !call.Has("at") ? call.World.Entity : call["at"], call.GetText("sound"), isPoint ? point : null)
            {
                Volume = call.GetRange("volume") ?? NumberRange.One,
                Pitch = call.GetRange("pitch") ?? NumberRange.One,
            };
        }, onlyShows: true);
    }
}
