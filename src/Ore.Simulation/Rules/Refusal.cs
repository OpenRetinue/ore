// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Globalization;
using System.Text;
using Ore.Content;
using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <summary>Why something that was asked for did not happen.</summary>
/// <remarks>The reason is a message template, as in structured logging: names in braces stand for the fields, such as
/// <c>it costs {Number:0.#} {Of}</c>, and the text is joined only when <see cref="Reason"/> is read. So a refusal that is made often
/// and seldom said builds no text. A brace that names no field stays as it is. The template is the default English text of
/// <see cref="Kind"/>.</remarks>
public sealed record Refusal
{
    private readonly string _template;

    // Made only for a mistake in what the game asks for, or when something is refused with values that the template names.
    [IgnoreAllocation]
    internal static Refusal With(
        string template, DefinitionId kind = default, EntityId about = default, object? subject = null, double? number = null, DefinitionId of = default,
        bool isMistake = false) =>
        new(template) { Kind = kind, About = about, Subject = subject, Number = number, Of = of, IsMistake = isMistake };

    // Made only for a mistake in what the game asks for.
    [IgnoreAllocation]
    internal static Refusal Mistake(
        string template, EntityId about = default, object? subject = null, double? number = null, DefinitionId of = default) =>
        new(template) { About = about, Subject = subject, Number = number, Of = of, IsMistake = true };

    /// <param name="reason">The reason, or its template.</param>
    public Refusal(string reason)
    {
        ArgumentNullException.ThrowIfNull(reason);
        _template = reason;
    }

    /// <summary>Why, in words, with the fields that its template names filled in.</summary>
    public string Reason
    {
        get => Join();
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            _template = value;
        }
    }

    /// <summary>The reason as it was given, with the names of its fields in braces.</summary>
    public string Template => _template;

    /// <summary>What the reason names that no other field holds, such as a condition that is needed, or null.</summary>
    public object? Subject { get; init; }

    /// <summary>Whether the reason begins with the kind and the target of <see cref="Claim"/>.</summary>
    internal bool NamesClaim { get; init; }

    /// <summary>Whether somebody asked for what can never be, such as harm to something without life. The log has that as a
    /// warning, even for an operation that is often refused.</summary>
    public bool IsMistake { get; init; }

    /// <summary>The name of the reason. An interface can say it in its own words, or another language, from the kind and the fields.
    /// Every refusal of the engine has one, except a mistake. A game adds its own.</summary>
    public DefinitionId Kind { get; init; }

    /// <summary>What the reason is about, such as the item that has no room, or the default.</summary>
    public EntityId About { get; init; }

    /// <summary>A number that belongs to the reason, such as the seconds that are left, or null.</summary>
    public double? Number { get; init; }

    /// <summary>What the number counts, such as <c>mana</c>, or the default.</summary>
    public DefinitionId Of { get; init; }

    /// <summary>The claim that could not be had, if that is why.</summary>
    public Claim? Claim { get; init; }

    /// <summary>The condition of its owner that stops or ends a rule, if that is why, see
    /// <see cref="Rule{TParameters}.GetStoppedBy"/> and <see cref="ClaimOptions.NewOrders"/>.</summary>
    public ClaimKind? Condition { get; init; }

    /// <summary>What it was to happen to, or to change, does not exist or no longer does.</summary>
    public static Refusal Gone { get; } = new("gone") { Kind = new("ore:gone") };

    /// <summary>They cannot be targeted by whoever asks, see <see cref="WorldView.CanTarget"/>.</summary>
    public static Refusal NotTargetable { get; } = new("they cannot be targeted") { Kind = new("ore:not-targetable") };

    /// <summary>More was asked for than may land at once, as <see cref="World.MostRequestsPerStep"/> and
    /// <see cref="World.LongestChain"/> say.</summary>
    public static Refusal Dropped { get; } = new("dropped") { Kind = new("ore:dropped") };

    /// <summary>The operation failed with an exception before it changed anything, or a rule ended since a call of it threw one, as <see cref="Rule.EndsWhenItThrows"/> says.</summary>
    public static Refusal Failed { get; } = new("failed") { Kind = new("ore:failed") };

    private string Join()
    {
        if (!NamesClaim && !_template.Contains('{', StringComparison.Ordinal))
        {
            return _template;
        }
        StringBuilder text = new();
        if (NamesClaim && Claim is { } claim)
        {
            text.Append(CultureInfo.CurrentCulture, $"'{claim.Kind}' of {claim.Target}: ");
        }
        int at = 0;
        while (at < _template.Length)
        {
            int open = _template.IndexOf('{', at);
            int close = open < 0 ? -1 : _template.IndexOf('}', open);
            if (close < 0)
            {
                text.Append(_template, at, _template.Length - at);
                break;
            }
            text.Append(_template, at, open - at);
            ReadOnlySpan<char> name = _template.AsSpan(open + 1, close - open - 1);
            int colon = name.IndexOf(':');
            string? format = colon < 0 ? null : name[(colon + 1)..].ToString();
            if (!TryAppend(text, colon < 0 ? name : name[..colon], format))
            {
                text.Append(_template, open, close - open + 1);
            }
            at = close + 1;
        }
        return text.ToString();
    }

    private bool TryAppend(StringBuilder text, ReadOnlySpan<char> name, string? format)
    {
        switch (name)
        {
            case nameof(Number) when Number is { } number:
                text.Append(number.ToString(format, CultureInfo.CurrentCulture));
                return true;
            case nameof(Of):
                text.Append(Of.ToString());
                return true;
            case nameof(About):
                text.Append(About.ToString());
                return true;
            case nameof(Subject) when Subject is not null:
                text.Append(Subject.ToString());
                return true;
            case nameof(Condition) when Condition is not null:
                text.Append(Condition.ToString());
                return true;
            default:
                return false;
        }
    }
}
