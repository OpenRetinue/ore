// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Content;

/// <summary>
/// The code of a kind of content problem, declared once beside the rule that reports it. A code is made of capitals,
/// digits and hyphens, so that logs and tools can find it.
/// </summary>
public sealed record ContentErrorCode
{
    /// <summary>Makes a code from capitals, digits and hyphens, and refuses anything else with an <see cref="ArgumentException"/>.</summary>
    public ContentErrorCode(string value)
    {
        ArgumentException.ThrowIfNullOrEmpty(value);
        if (!value.All(static letter => char.IsAsciiLetterUpper(letter) || char.IsAsciiDigit(letter) || letter == '-'))
        {
            throw new ArgumentException(
                $"A code is made of capitals, digits and hyphens, not '{value}'.", nameof(value));
        }
        Value = value;
    }

    /// <summary>The code as written, such as <c>CONTENT-SYNTAX</c>.</summary>
    public string Value { get; }

    /// <summary>The code as written.</summary>
    public override string ToString() => Value;
}
