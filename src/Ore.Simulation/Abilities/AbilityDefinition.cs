// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;
using System.Text.Json.Serialization;
using Ore.Content;
using Ore.Content.Formulas;
using Ore.Simulation.Attributes;
using Ore.Simulation.Definitions;
using Ore.Simulation.Growth;
using Ore.Simulation.Items;
using Ore.Simulation.Things;

namespace Ore.Simulation.Abilities;

/// <summary>Something that somebody can do to somebody or at a point: a blow, a shot, a spell or a leap. A game builds its own record upon it,
/// such as one with an icon, and one definition builds upon others through <c>inherits</c>.</summary>
/// <remarks>It goes through four stages. The user gets there, winds up, has the effect, and recovers. What has to hold is checked at the order and
/// once more at the effect. A formula can read the <c>user</c>, and what is done at a target also the <c>target</c>.</remarks>
public record AbilityDefinition : IDefinition, ITrains
{
    /// <inheritdoc/>
    public required DefinitionId Id { get; init; }

    /// <summary>The kinds of target that it is for, of which one is enough: those of <see cref="AbilityOptions.TargetKinds"/>, <c>self</c>,
    /// <c>anybody</c> but the user, <c>point</c>, and <c>direction</c> for a point that says only which way. With <c>dead</c> it is for the dead only, and without it for nobody who is dead.</summary>
    [JsonConverter(typeof(OneOrMoreJsonConverter<string>))]
    public IReadOnlyList<string> Targets { get; init; } = [];

    /// <summary>The kinds of target that it is not for, although one of <see cref="Targets"/> fits.</summary>
    [JsonConverter(typeof(OneOrMoreJsonConverter<string>))]
    public IReadOnlyList<string> Refuses { get; init; } = [];

    /// <summary>The events that start it in place of an order, see <see cref="AbilityEventNames"/>. Whoever knows it then uses it by itself on the
    /// other who takes part in the event, or on themselves if it is for them only. Nobody can order it, and no reaction answers a reaction, but for
    /// <see cref="AbilityEventNames.Dies"/>, <see cref="AbilityEventNames.Emptied"/> and <see cref="AbilityEventNames.Filled"/>.
    /// <see cref="TakesPlace"/>, <see cref="StandsStill"/>, <see cref="Repeats"/> and <see cref="Ai"/> mean nothing for it.</summary>
    [JsonConverter(typeof(OneOrMoreJsonConverter<string>))]
    public IReadOnlyList<string> On { get; init; } = [];

    /// <summary>With <see cref="AbilityEventNames.Emptied"/> and <see cref="AbilityEventNames.Filled"/>: the amount of the user that they are about, by its name in
    /// <see cref="AbilityOptions.Amounts"/> or <see cref="Amounts.GameAmounts"/>.</summary>
    public string? Of { get; init; }

    /// <summary>How likely the event starts it, from 0 to 1, or null for always.</summary>
    public Formula? Chance { get; init; }

    /// <summary>Which blows it reacts to, for <c>struck</c> and <c>strikes</c>.</summary>
    public AbilityHits? Hits { get; init; }

    /// <summary>Whose blows they are, such as for whom they count and whom they anger.</summary>
    public AbilitySource Source { get; init; }

    /// <summary>How far away the target may be. Only what is for the user alone does without.</summary>
    public AbilityRange? Range { get; init; }

    /// <summary>Whether nothing solid may be between the user and the target. A condition reads the user, and is asked anew for each use.</summary>
    public FlagOrCondition NeedsSight { get; init; }

    /// <summary>With <see cref="NeedsSight"/>: from where it is asked.</summary>
    public SightOrigin SeenFrom { get; init; }

    /// <summary>The place on the body of the user, or on an item that they have in use, where it is seen to be done, by its name in <see cref="EntityDefinition.AttachmentPoints"/>, such as a ward from
    /// the free hand. Its shots leave from there too, unless they have an <see cref="AbilityShooting.AttachmentPoint"/>. Null for that of its shots.</summary>
    public string? AttachmentPoint { get; init; }

    /// <summary>Whether the user stands in a place of their own around the target, as for a blow.</summary>
    public bool TakesPlace { get; init; }

    /// <summary>Whether the user does not follow the target from the beginning of the wind-up to the end of the recovery. The order keeps its place at the target meanwhile and goes on
    /// afterwards. Other orders move the user as ever. While a target that walks would be out of reach at <see cref="AbilityRange.SettlesAt"/>, the user comes nearer first, and strikes all the same once they come no nearer.
    /// Without <see cref="TakesPlace"/> nobody follows then anyway.</summary>
    public bool StandsStill { get; init; }

    /// <summary>What an attack with it counts for in <see cref="Orders.OrderOptions.AttackLimit"/> from the approach on, or null for 1. With 0 it takes nothing of the limit and
    /// never waits for it. It reads the user as the approach begins.</summary>
    public Formula? AttackWeight { get; init; }

    /// <summary>A run to the target from within <see cref="Range"/>, before the wind-up.</summary>
    public AbilityRun? RunsIn { get; init; }

    /// <summary>What has to hold. The reason of the first that does not is told.</summary>
    public IReadOnlyList<UseNeed> Needs { get; init; } = [];

    /// <summary>What it costs, by the names of <see cref="AbilityOptions.Amounts"/>.</summary>
    public IReadOnlyDictionary<string, AbilityCost> Costs { get; init; } = new Dictionary<string, AbilityCost>();

    /// <summary>The items that it uses up, such as an arrow, paid for with the costs.</summary>
    public IReadOnlyList<ItemCost> Takes { get; init; } = [];

    /// <summary>The amounts that have to be full and are spent whole, such as a charge.</summary>
    [JsonConverter(typeof(OneOrMoreJsonConverter<string>))]
    public IReadOnlyList<string> Spends { get; init; } = [];

    /// <summary>How long it cannot be used again, or null if it can at once.</summary>
    public AbilityCooldown? Cooldown { get; init; }

    /// <summary>When all of it is paid, the cooldown included. Nothing is given back.</summary>
    public AbilityPayment PaysAt { get; init; }

    /// <summary>Seconds until the effect, or null for none. Like <see cref="Lasts"/> and <see cref="Recovery"/> it reads the user, and the target if the ability is for
    /// somebody, and is worked out when the use begins.</summary>
    public Formula? WindUp { get; init; }

    /// <summary>Seconds after the effect, or after <see cref="Lasts"/>, until the user can use another ability. They may walk meanwhile.</summary>
    public Formula? Recovery { get; init; }

    /// <summary>Seconds after the effect for which the user goes on with it, such as a beam that they hold. What ends with the action ends then.
    /// </summary>
    public Formula? Lasts { get; init; }

    /// <summary>What happens at the effect, in this order.</summary>
    public IReadOnlyList<AbilityEffect> Do { get; init; } = [];

    /// <summary>What happens where each shot ends. The <c>target</c> is whoever it struck, if it struck somebody.</summary>
    public IReadOnlyList<AbilityEffect> OnHit { get; init; } = [];

    /// <summary>What stays, after <see cref="Do"/>.</summary>
    public AbilityLeaves? Leaves { get; init; }

    /// <summary>What its user gains experience in, by the harm that it does and the life that it heals. Without it, it is what the weapon trains. What a
    /// creature does that it has summoned trains it too.</summary>
    public DefinitionReference<AttributeDefinition>? Trains { get; init; }

    /// <summary>The names by which others mean it, such as <see cref="ChangeAbilities"/> and <see cref="Combat.AvoidanceStep.ExceptMarks"/>, for example <c>fire</c>.</summary>
    public IReadOnlyList<DefinitionId> Marks { get; init; } = [];

    /// <summary>Whether it has one of these marks. With none given it has none.</summary>
    public bool HasAnyMark(IReadOnlyList<DefinitionId> marks)
    {
        ArgumentNullException.ThrowIfNull(marks);
        for (int index = 0; index < marks.Count; index++)
        {
            for (int own = 0; own < Marks.Count; own++)
            {
                if (Marks[own] == marks[index])
                {
                    return true;
                }
            }
        }
        return false;
    }

    /// <summary>The conditions of the user that end it and under which it cannot begin, by the names of
    /// <see cref="AbilityOptions.Conditions"/>.</summary>
    [JsonConverter(typeof(OneOrMoreJsonConverter<string>))]
    public IReadOnlyList<string> StoppedBy { get; init; } = [];

    /// <summary>Whether an order to walk ends it before the recovery. With false the user walks while it goes on. An order to stop ends it either way. An order to use another ability waits, see <see cref="EndedBy"/>.</summary>
    public bool MoveEnds { get; init; } = true;

    /// <summary>With <see cref="MoveEnds"/>: the share of the wind-up, from 0 to 1, from which on an order to walk or to stop waits for the effect in place of ending the use, or null for
    /// <see cref="AbilityOptions.MoveEndsUntil"/>. With 0 it waits from the beginning of the wind-up, and with 1 never. A use that an event has started does not go on for it.</summary>
    public float? MoveEndsUntil { get; init; }

    /// <summary>The marks of the abilities that end it, at any stage and also with <see cref="MoveEnds"/> off: an order for another ability with one of them
    /// ends it at once unless that order is refused, and its user then begins or goes to the target. An order for any other ability waits until this one is over.</summary>
    public IReadOnlyList<DefinitionId> EndedBy { get; init; } = [];

    /// <summary>Whether harm to the user ends it before the effect.</summary>
    public bool HarmEnds { get; init; }

    /// <summary>Whether a target that is out of reach or out of sight at <see cref="AbilityRange.SettlesAt"/> ends it at once. If not, the user goes on into <see cref="Lasts"/> and <see cref="Recovery"/> as after a hit. It has no
    /// effect either way, and nothing is paid at the effect. <see cref="AbilityMissed"/> tells it.</summary>
    public bool MissEnds { get; init; } = true;

    /// <summary>Whether the user goes on until they are told otherwise.</summary>
    public bool Repeats { get; init; }

    /// <summary>Whether it is only seen, such as a salute, or a spell in a scene that makes the outcome itself. It has neither <see cref="Do"/> nor
    /// <see cref="Leaves"/>, and all else is as for any other ability, its events too.</summary>
    public bool IsCosmetic { get; init; }

    /// <summary>Whether a use is no order: it takes effect in the next step, and whatever the user does goes on, such as a walk, an attack or another ability. It is for
    /// what takes no time, and a target has to be in reach already.</summary>
    public bool IsImmediate { get; init; }

    /// <summary>Whether somebody who is held can use it too, whatever holds them, such as a potion for whoever is stunned. It goes only with <see cref="IsImmediate"/>.
    /// <see cref="StoppedBy"/> still refuses it, also by the name of a hold.</summary>
    public bool UsableWhileHeld { get; init; }

    /// <summary>When a brain uses it.</summary>
    public AbilityAi Ai { get; init; } = new();

    IEnumerable<DefinitionReference<AttributeDefinition>?> ITrains.Trained => [Trains];
}

/// <summary>The events that an ability can have in <see cref="AbilityDefinition.On"/>.</summary>
public static class AbilityEventNames
{
    /// <summary>A blow has hit the user. The other is whoever struck.</summary>
    public const string Struck = "struck";

    /// <summary>The user has lost life, by a blow or otherwise. The other is whoever did it, if anybody.</summary>
    public const string Harmed = "harmed";

    /// <summary>A blow of the user has hit the other.</summary>
    public const string Strikes = "strikes";

    /// <summary>The other has died of a blow or harm of the user.</summary>
    public const string Kills = "kills";

    /// <summary>The user has died. The other is whoever did it, if anybody. What it does begins in the next step, where the user died and with their numbers of
    /// that moment, whatever has become of them. It answers a death by a reaction too.</summary>
    public const string Dies = "dies";

    /// <summary>The amount <see cref="AbilityDefinition.Of"/> of the user has fallen to 0. The other is whoever did it, if anybody, which can be the user. It answers what a
    /// reaction has taken too.</summary>
    public const string Emptied = "emptied";

    /// <summary>The amount <see cref="AbilityDefinition.Of"/> of the user has risen to its maximum. Otherwise as <see cref="Emptied"/>.</summary>
    public const string Filled = "filled";

    internal static readonly string[] All = [Struck, Harmed, Strikes, Kills, Dies, Emptied, Filled];

    internal static bool IsOfAmount(string name) => name is Emptied or Filled;
}

/// <summary>Whose deed it is what an ability does.</summary>
public enum AbilitySource
{
    /// <summary>Whoever uses it, also if they are dead by then.</summary>
    User,

    /// <summary>With <see cref="AbilityEventNames.Dies"/>: whoever caused the death, or nobody. <see cref="Abilities.TryGetOrigin"/> of the means of a blow still tells who died.</summary>
    Killer,

    /// <summary>Whoever gave the user the ability, such as with a status, or created the user with an ability, and the user if nobody did. Its formulas can read
    /// them as <c>maker</c>, and who is an enemy is seen from them. Of somebody who is gone each name is 0, and nobody is their enemy.</summary>
    Maker,
}

/// <summary>How far away a target may be, along the ground in metres and measured as <see cref="From"/> says. The formulas cannot read the target. Whoever touches the target is never too
/// far away.</summary>
public sealed record AbilityRange
{
    /// <summary>Between which points it is measured, <see cref="AbilityDefinition.RunsIn"/> included.</summary>
    public AbilityRangeFrom From { get; init; }

    /// <summary>Nearer than this it cannot begin.</summary>
    public Formula? Least { get; init; }

    /// <summary>Farther than this it cannot begin, in metres.</summary>
    public required Formula Most { get; init; }

    /// <summary>How much farther than <see cref="Most"/> the target may be once the use has begun, in metres, or null for <see cref="AbilityOptions.SpareRange"/> and
    /// <see cref="AbilityOptions.SpareShare"/>. With <see cref="AbilityDefinition.RunsIn"/> it is added to where the run ends.</summary>
    public Formula? Spare { get; init; }

    /// <summary>The share of the wind-up, from 0 to 1, at which the range and <see cref="AbilityDefinition.NeedsSight"/> are asked for the last time, or null for
    /// <see cref="AbilityOptions.SettlesAt"/>. With 0 that is as the wind-up begins, and with 1 at the effect. Whoever is too far away or out of sight then is missed, as
    /// <see cref="AbilityDefinition.MissEnds"/> says.</summary>
    public float? SettlesAt { get; init; }
}

/// <summary>Between which points the range of an ability is measured. Of a box, such as a door, it is always the nearest point.</summary>
public enum AbilityRangeFrom
{
    /// <summary>From the edge of the user to that of the target. Half of the width of each is that of the body, or what <see cref="AbilityOptions.GetHalfWidth"/> says.</summary>
    Edges,

    /// <summary>From middle to middle, so that it is the same for a small and for a large target.</summary>
    Middles,
}

/// <summary>A run at a target.</summary>
/// <param name="Speed">In metres per second, above 0.</param>
/// <param name="To">How far from the target it ends, as in <see cref="AbilityRange"/>.</param>
public sealed record AbilityRun(float Speed, float To);

/// <summary>Who has a cooldown or pays.</summary>
public enum AbilityHolder
{
    /// <summary>Whoever uses it.</summary>
    User,

    /// <summary>The group of the user.</summary>
    Group,
}

/// <summary>What an ability takes of one amount. Content writes the number, or an object with <c>amount</c> and <c>of</c>.</summary>
/// <param name="Amount">How much.</param>
/// <param name="Of">Whose amount it is. Whoever is in no group cannot pay with that of a group.</param>
[ShortForm("amount")]
public sealed record AbilityCost(Formula Amount, AbilityHolder Of = AbilityHolder.User);

/// <summary>How long an ability cannot be used again, and what else waits with it.</summary>
public sealed record AbilityCooldown
{
    /// <summary>How many seconds pass before it can be used again. It reads the user when the ability is paid.</summary>
    public required Formula Seconds { get; init; }

    /// <summary>Who waits. With <see cref="AbilityHolder.Group"/> it is everybody in the group of the user, or the user if they are in none.
    /// </summary>
    public AbilityHolder Of { get; init; }

    /// <summary>Other names that wait as long, such as <c>shouts</c>. All abilities that have such a name wait for it.</summary>
    public IReadOnlyList<DefinitionId> Shared { get; init; } = [];
}

/// <summary>When an ability is paid for.</summary>
public enum AbilityPayment
{
    /// <summary>The moment of the effect, so one that is broken off before costs nothing.</summary>
    Effect,

    /// <summary>The beginning of the run or the wind-up.</summary>
    Start,
}

/// <summary>From where the user has to see the target.</summary>
public enum SightOrigin
{
    /// <summary>From where the first shot leaves, if that is an attachment point, and otherwise from the eyes. So whoever has a clear line strikes.</summary>
    Shot,

    /// <summary>From the eyes, also if the shot leaves lower and a wall between them stops it.</summary>
    Eyes,
}
