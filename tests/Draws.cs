// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

/// <summary>Draws like a <see cref="Random"/> from numbers that a CsCheck generator made, so that a trial that was written with
/// draws shrinks: smaller numbers give the first choice, and a trial that has used them all gets it too. A single is from 0.001 up.</summary>
internal sealed class Draws(uint[] numbers)
{
    private int _next;

    public int Next(int below) => (int)(Take() % (uint)below);

    public int Next(int least, int below) => least + Next(below - least);

    // Never 0, which shrinking goes to and which a throw or a shape would refuse.
    public float NextSingle() => 0.001f + (0.998f * ((Take() >> 8) / 16777216f));

    private uint Take() => _next < numbers.Length ? numbers[_next++] : 0;
}
