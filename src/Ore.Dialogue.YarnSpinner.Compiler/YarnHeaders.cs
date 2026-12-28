// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Globalization;

namespace Ore.Dialogue.YarnSpinner.Compiler;

/// <summary>The headers of a node that say how the talk that begins there behaves.</summary>
public static class YarnHeaders
{
    /// <summary><see cref="ConversationSettings.StopsWorld"/>, <c>true</c> or <c>false</c>.</summary>
    public const string StopsWorld = "stops_world";

    /// <summary><see cref="ConversationSettings.EndsWhenAttacked"/>, <c>true</c> or <c>false</c>.</summary>
    public const string EndsWhenAttacked = "ends_when_attacked";

    /// <summary><see cref="ConversationSettings.Turns"/>, <c>true</c> or <c>false</c>.</summary>
    public const string Turns = "turns_to_speaker";

    /// <summary><see cref="ConversationSettings.GathersParty"/>, <c>party</c> or left out.</summary>
    public const string Gathers = "gathers";

    /// <summary><see cref="ConversationSettings.SecondsPerLine"/>, a number above 0.</summary>
    public const string SecondsPerLine = "seconds_per_line";

    internal static ConversationSettings Read(IEnumerable<KeyValuePair<string, string>> headers, Action<string, string> report)
    {
        ConversationSettings settings = new();
        foreach ((string key, string value) in headers)
        {
            settings = key switch
            {
                StopsWorld => settings with { StopsWorld = Flag(key, value) },
                EndsWhenAttacked => settings with { EndsWhenAttacked = Flag(key, value) },
                Turns => settings with { Turns = Flag(key, value) },
                Gathers => settings with { GathersParty = Party(key, value) },
                SecondsPerLine => settings with { SecondsPerLine = Seconds(key, value) },
                _ => settings,
            };
        }
        return settings;

        bool Flag(string key, string value)
        {
            if (value is not ("true" or "false"))
            {
                report(key, $"The header '{key}' is true or false, not '{value}'.");
            }
            return value == "true";
        }

        bool Party(string key, string value)
        {
            if (value != "party")
            {
                report(key, $"The header '{key}' is party or left out, not '{value}'.");
            }
            return value == "party";
        }

        float? Seconds(string key, string value)
        {
            if (float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out float seconds) && float.IsFinite(seconds) && seconds > 0)
            {
                return seconds;
            }
            report(key, $"The header '{key}' is a number above 0, not '{value}'.");
            return null;
        }
    }
}
