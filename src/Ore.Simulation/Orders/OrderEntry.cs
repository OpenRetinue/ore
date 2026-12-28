// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Globalization;
using System.Text;
using Ore.Content;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Orders;

/// <summary>What the world answered to an order.</summary>
public enum OrderAnswer
{
    /// <summary>It is no order but a line of the game, or says that a world begins.</summary>
    None,

    /// <summary>It was taken. How it ended is in <see cref="OrderEntry.End"/>.</summary>
    Taken,

    /// <summary>It was refused, for the reason that <see cref="OrderEntry.MakeRefusal"/> gives.</summary>
    Refused,
}

/// <summary>A line of <see cref="PlayerOrders"/>.</summary>
/// <remarks>The names were taken with the order, since whoever it was may be gone. The entities are those of the world that was played then.</remarks>
public readonly record struct OrderEntry
{
    /// <summary>It counts up over all worlds, also within a step, such as for orders during a pause.</summary>
    public long Number { get; init; }

    /// <summary>The step in which it was given first.</summary>
    public long FirstStep { get; init; }

    /// <summary>The step in which it was given last without a change, such as by a button that stays pressed.</summary>
    public long LastStep { get; init; }

    /// <summary>How often the world was asked for it.</summary>
    public int Times { get; init; }

    /// <inheritdoc cref="OrderGiving.With"/>
    public long With { get; init; }

    /// <inheritdoc cref="OrderGiving.By"/>
    public DefinitionId By { get; init; }

    /// <summary>The <see cref="OrderKind{TOrder}.Name"/>, or the default for a line that is no order.</summary>
    public DefinitionId Kind { get; init; }

    /// <summary>Who was told.</summary>
    public EntityId Who { get; init; }

    /// <summary>The name of <see cref="Who"/>, as <see cref="PlayerOrdersOptions.NameOf"/> gave it, or the default if they had none.</summary>
    public DefinitionId WhoName { get; init; }

    /// <summary>What the order said, such as its target.</summary>
    public OrderNote Note { get; init; }

    /// <summary>As <see cref="WhoName"/>, for the target in the <see cref="Note"/>.</summary>
    public DefinitionId TargetName { get; init; }

    /// <summary>As <see cref="WhoName"/>, for the receiver in the <see cref="Note"/>.</summary>
    public DefinitionId ReceiverName { get; init; }

    /// <summary>The rule that it has started, or the default for none.</summary>
    public EntityId Started { get; init; }

    /// <summary>Whether it was taken. It does not say whether it was carried out.</summary>
    public OrderAnswer Answer { get; init; }

    /// <summary>How <see cref="Started"/> ended, or null while it is under way, if it has started nothing, and if its world was left before.</summary>
    public EndReason? End { get; init; }

    /// <summary>The step in which it ended, or 0.</summary>
    public long EndStep { get; init; }

    /// <summary>What a line says that is no order, or null.</summary>
    public string? Text { get; init; }

    internal RefusalNote Why { get; init; }

    /// <summary>The <see cref="Refusal.Kind"/> of why it was refused, or why it failed later, or the default.</summary>
    public DefinitionId WhyKind => Why.Kind;

    /// <summary>Makes anew why it was refused, or why it failed or was stopped later, or gives null.</summary>
    public Refusal? MakeRefusal() => Why.Template is null ? null : Why.ToRefusal();

    /// <summary>The line for the report of a fault, such as <c>41230 pointer: hero ore:walk to 3.0 0.0 4.5: taken, done at 41410</c>.</summary>
    public override string ToString()
    {
        CultureInfo culture = CultureInfo.InvariantCulture;
        StringBuilder line = new();
        line.Append(culture, $"{FirstStep}");
        if (LastStep != FirstStep)
        {
            line.Append(culture, $"-{LastStep}");
        }
        if (Answer == OrderAnswer.None)
        {
            return line.Append(' ').Append(Text).ToString();
        }
        if (By != default)
        {
            line.Append(culture, $" {By}:");
        }
        line.Append(culture, $" {NameOf(WhoName, Who)} {Kind}");
        if (Note.What != default)
        {
            line.Append(culture, $" {Note.What}");
        }
        if (Note.Number is { } number)
        {
            line.Append(culture, $" {number:0.##}");
        }
        if (Note.Target != default)
        {
            line.Append(culture, $" at {NameOf(TargetName, Note.Target)}");
        }
        if (Note.Receiver != default)
        {
            line.Append(culture, $" for {NameOf(ReceiverName, Note.Receiver)}");
        }
        if (Note.Place is { } place)
        {
            line.Append(culture, $" to {place.X:0.0} {place.Y:0.0} {place.Z:0.0}");
        }
        line.Append(": ").Append(Answer == OrderAnswer.Taken ? "taken" : "refused");
        if (End is { } end)
        {
            string how = end switch
            {
                EndReason.Finished => "done",
                EndReason.Failed => "broken off",
                EndReason.Cancelled => "stopped",
                EndReason.Replaced => "replaced",
                _ => $"ended by {end}",
            };
            line.Append(culture, $", {how} at {EndStep}");
        }
        if (MakeRefusal() is { } why)
        {
            line.Append(culture, $", {why.Reason}");
            if (why.Kind != default)
            {
                line.Append(culture, $" ({why.Kind})");
            }
        }
        return line.ToString();
    }

    private static string NameOf(DefinitionId name, EntityId entity) => name != default ? name.ToString() : entity.ToString();
}

// The fields of a refusal. The refusal itself would live as long as the list and then be garbage.
internal readonly record struct RefusalNote(
    DefinitionId Kind, string? Template, EntityId About, double? Number, DefinitionId Of, object? Subject, ClaimKind? Condition, ClaimKind? Claim, EntityId ClaimOf,
    bool NamesClaim, bool IsMistake)
{
    public static RefusalNote From(Refusal why) => new(
        why.Kind, why.Template, why.About, why.Number, why.Of, why.Subject, why.Condition, why.Claim?.Kind, why.Claim?.Target ?? default, why.NamesClaim, why.IsMistake);

    public Refusal ToRefusal() => new(Template!)
    {
        Kind = Kind,
        About = About,
        Number = Number,
        Of = Of,
        Subject = Subject,
        Condition = Condition,
        Claim = Claim is null ? null : new Claim(Claim, ClaimOf, 0, default),
        NamesClaim = NamesClaim,
        IsMistake = IsMistake,
    };
}
