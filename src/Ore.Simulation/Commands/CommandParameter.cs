// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Globalization;
using System.Numerics;
using System.Text.Json;
using Ore.Content;
using Ore.Content.Formulas;
using Ore.Simulation.Facts;
using Ore.Simulation.Regions;

namespace Ore.Simulation.Commands;

/// <summary>What a command has to be given.</summary>
public sealed class CommandParameter
{
    private CommandParameter(string name, string kind, Func<string, GameCommands, object?> parse) => (Name, Kind, Parse) = (name, kind, parse);

    private CommandParameter(string name, string kind, Func<string, bool> isKnown)
        : this(name, kind, static (text, _) => text) => IsKnown = isKnown;

    /// <summary>The name by which content gives it and <see cref="CommandCall"/> reads it.</summary>
    public string Name { get; }

    /// <summary>Whether content can leave it out, see <see cref="AsOptional"/>.</summary>
    public bool IsOptional { get; private init; }

    internal bool IsSeveral { get; private init; }

    /// <summary>Whether it names a role or a thing.</summary>
    internal bool NamesSomebody { get; private init; }

    /// <summary>Whether it names one who takes an order.</summary>
    internal bool IsActor { get; private init; }

    internal string Kind { get; }

    internal Func<string, GameCommands, object?> Parse { get; }

    internal Func<string, bool>? IsKnown { get; }

    /// <summary>The same, for content that may leave it out. <see cref="CommandCall.Has"/> tells whether it did. Only optional ones can come after it.</summary>
    public CommandParameter AsOptional() => IsKnown is { } isKnown ? new(Name, Kind, isKnown) { IsOptional = true } : new(Name, Kind, Parse) { IsOptional = true, IsSeveral = IsSeveral, NamesSomebody = NamesSomebody, IsActor = IsActor };

    /// <summary>The same, for somebody whom the command asks about when it is given, such as where they stand. A thing of a level that the regions have not made is then not
    /// there. Any other command makes it.</summary>
    public CommandParameter AsPresent() => new(Name, Kind, (text, commands) => Parse(text, commands) switch
    {
        PersonName person => person with { IsPresent = true },
        PersonNames several => several with { People = [.. several.People.Select(static person => person with { IsPresent = true })] },
        var other => other,
    })
    {
        IsOptional = IsOptional,
        IsSeveral = IsSeveral,
        NamesSomebody = NamesSomebody,
        IsActor = IsActor,
    };

    /// <summary>The same, for a thing of a level that is not made for the command where content sets a <see cref="Flag"/> of it, since the command waits for the thing then. It reads who
    /// is meant with <see cref="CommandCall.TryGetName"/>.</summary>
    /// <param name="flag">The name of the parameter for the flag.</param>
    public CommandParameter AsAwaited(string flag) => new(Name, Kind, (text, commands) => Parse(text, commands) is PersonName person ? person with { AwaitedIf = flag } : null)
    {
        IsOptional = IsOptional,
        NamesSomebody = NamesSomebody,
        IsActor = IsActor,
    };

    /// <summary>Somebody or something that takes part, named by a role, such as <c>listener</c>, or by a name of a level. In a world of regions, a thing of a level that is not
    /// made or was removed is made for the command, asleep. It comes to be in the same step, before what the command asks for, so ask about it where that is resolved, or
    /// see <see cref="AsPresent"/>.</summary>
    public static CommandParameter Somebody(string name) => new(
        name, "a role or a thing of a level", (text, commands) => commands.FindPerson(text))
    { NamesSomebody = true };

    /// <summary>As <see cref="Somebody"/>, or a list of such names. The command is given once for each of them, and finds that one as <see cref="CommandCall.this"/>.
    /// A role that nobody has is passed over. Whoever is not there, and what is refused for one, is reported, and the rest goes on. It is for a command that is done
    /// at once, and a command has one at most.</summary>
    public static CommandParameter Several(string name) => new(
        name, "a role, a thing of a level or a list of them", (text, commands) => PersonNames.Read(text, commands))
    {
        IsSeveral = true,
        NamesSomebody = true,
    };

    /// <summary>As <see cref="Somebody"/>, for somebody who takes an order, such as whoever walks. A scene gives orders only to those who have
    /// one of its roles.</summary>
    public static CommandParameter Actor(string name) => new(
        name, "a role or a thing of a level", (text, commands) => commands.FindPerson(text) is { } person ? person with { TakesOrder = true, IsPresent = true } : null)
    {
        NamesSomebody = true,
        IsActor = true,
    };

    /// <summary>As <see cref="Actor"/>, or a list of such names. The command is given once for all of them who are there, and finds them with <see cref="CommandCall.GetAll"/>.</summary>
    public static CommandParameter Actors(string name) => new(
        name, "a role, a thing of a level or a list of them",
        (text, commands) => PersonNames.Read(text, commands) is { } all ? new PersonNames([.. all.People.Select(static person => person with { TakesOrder = true, IsPresent = true })]) { AreTogether = true } : null)
    {
        IsSeveral = true,
        NamesSomebody = true,
    };

    /// <summary>As <see cref="Somebody"/>, for somebody whom the command takes out of the world. A scene lets them go before, and gives nothing more to them.</summary>
    public static CommandParameter Leaving(string name) => new(
        name, "a role or a thing of a level", (text, commands) => commands.FindPerson(text) is { } person ? person with { Leaves = true } : null)
    { NamesSomebody = true };

    /// <summary>As <see cref="Somebody"/>, or a point of the level as <c>[x, y, z]</c>, see <see cref="CommandCall.TryGetPoint"/>. In an ability it can also be
    /// <c>point</c>, where that was aimed or its shot ended, and within an area <c>middle</c>, the middle of that. <c>{ "before": "captain", "meters": 2 }</c> and
    /// <c>{ "between": ["captain", "gate"], "share": 0.5 }</c> are a point too, found when the command is given.</summary>
    public static CommandParameter Place(string name)
    {
        CommandParameter place = Written(name, PlaceForms.Name | PlaceForms.Point | PlaceForms.FoundOnce);
        return new(name, place.Kind, (text, commands) => PlaceName.TryRead(text, out PlaceName? known) ? known : place.Parse(text, commands)) { NamesSomebody = true };
    }

    /// <summary>As <see cref="Somebody"/>, a point of the level as <c>[x, y, z]</c>, a bone of somebody as <c>{ "of": "captain", "bone": "hand-r" }</c>, some metres from the middle
    /// of somebody by the way they face as <c>{ "of": "captain", "forward": 0.6, "up": 0.1 }</c>, or a place between two of the others as <c>{ "between": ["captain", { "of": "guard", "bone": "hand-l" }], "share": 0.5 }</c>, for <see cref="CommandCall.GetPlaceOnBody"/>. What is there goes along with them.</summary>
    public static CommandParameter PlaceOnBody(string name) => Written(name, PlaceForms.Name | PlaceForms.Point | PlaceForms.Bone | PlaceForms.Meters | PlaceForms.BetweenBodies | PlaceForms.Moment);

    // Whose place a moment keeps is looked up by the scene.
    private static CommandParameter Written(string name, PlaceForms forms) => new(
        name,
        WrittenPlace.Describe(forms),
        (text, commands) => WrittenPlace.Read(text, forms) is not { } place || (place.Form == PlaceForms.Name && commands.FindPerson(text) is null) ? null
            : place.Form != PlaceForms.Moment && place.Names.FirstOrDefault(one => commands.FindPerson(one) is null) is { } unknown ? throw new FormatException($"'{unknown}' is not a role or a thing of a level.")
            : place)
    {
        NamesSomebody = true,
    };

    /// <summary>As <see cref="Somebody"/>, for a prop of a scene. Only such a parameter takes one, see <see cref="PreparedCommand.TakesAs"/>.</summary>
    public static CommandParameter Prop(string name) => new(
        name, "a prop of a scene", (text, commands) => commands.FindPerson(text) is { } person ? person with { IsPresent = true, Props = PropUse.Only } : null)
    { NamesSomebody = true };

    /// <summary>The same, for somebody or a prop of a scene.</summary>
    internal CommandParameter OrProp() => new(Name, Kind, (text, commands) => Parse(text, commands) is PersonName person ? person with { Props = PropUse.Too } : null)
    {
        IsOptional = IsOptional,
        NamesSomebody = NamesSomebody,
        IsActor = IsActor,
    };

    /// <summary>Any finite number, for <see cref="CommandCall.GetNumber"/>. Content cannot write a formula here, as it can with <see cref="Formula"/>.</summary>
    public static CommandParameter Number(string name) => Number(name, float.NegativeInfinity);

    /// <param name="name">The name.</param>
    /// <param name="least">The least that it may be, such as 0 for an amount that cannot be negative.</param>
    public static CommandParameter Number(string name, float least) => new(
        name,
        float.IsNegativeInfinity(least) ? "a number" : $"a number of at least {least.ToString(CultureInfo.InvariantCulture)}",
        (text, _) => float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out float number) && float.IsFinite(number) && number >= least
            ? number
            : null);

    /// <summary>A number or two as <c>[least, most]</c>, for <see cref="CommandCall.GetRange"/>.</summary>
    /// <param name="name">The name.</param>
    /// <param name="isAboveZero">Whether 0 is too little. Below 0 is too little in any case.</param>
    internal static CommandParameter Range(string name, bool isAboveZero) => new(
        name,
        $"a number {(isAboveZero ? "above 0" : "of at least 0")} or two as [least, most]",
        (text, _) => NumberRange.Read(text) is { } range && (range.Least > 0 || (range.Least == 0 && !isAboveZero)) && range.Most >= range.Least && float.IsFinite(range.Most) ? range : null);

    /// <summary>A number that content can also write as a formula, such as <c>10 + user.power</c>, for <see cref="CommandCall.GetNumber"/>. It can read the roles
    /// that are there where the command is written, and is worked out when the command is given. For a command that a shot gives where it ends, that is when the shot
    /// leaves, unless the formula reads the target. A command whose formula gives no finite number is left out, and is an error of the world.</summary>
    /// <param name="name">The name.</param>
    /// <param name="least">What it counts as when it gives less, such as 0 for an amount that cannot be negative. A formula that reads nothing and gives less is a
    /// problem of the content.</param>
    /// <exception cref="ArgumentOutOfRangeException">The least is not a number.</exception>
    public static CommandParameter Formula(string name, double least = double.NegativeInfinity)
    {
        if (double.IsNaN(least))
        {
            throw new ArgumentOutOfRangeException(nameof(least), least, "The least is a number.");
        }
        return new(
            name,
            double.IsNegativeInfinity(least) ? "a number or a formula" : $"a number of at least {least.ToString(CultureInfo.InvariantCulture)} or a formula",
            (text, commands) => commands.ReadFormula(text) is var formula && formula.IsConstant && formula.Evaluate(null) is var value && float.IsFinite((float)value)
                ? value < least ? null : (float)value
                : new FormulaArgument(formula, least));
    }

    /// <summary>A value that is written in a form of its own, for <see cref="CommandCall.FindValue{T}"/>.</summary>
    /// <param name="name">The name.</param>
    /// <param name="kind">The form, for messages.</param>
    /// <param name="read">Gives null for a text without the form.</param>
    internal static CommandParameter InItsForm<T>(string name, string kind, Func<string, T?> read)
        where T : class => new(name, kind, (text, _) => read(text));

    /// <summary>True or false, for <see cref="CommandCall.GetFlag"/>.</summary>
    public static CommandParameter Flag(string name) => new(name, "true or false", (text, _) => bool.TryParse(text, out bool flag) ? flag : null);

    /// <summary>One of the values of an enum, written with a small first letter.</summary>
    internal static CommandParameter OneOf<T>(string name)
        where T : struct, Enum
    {
        Dictionary<string, object> values = Enum.GetValues<T>().ToDictionary(static value => JsonNamingPolicy.CamelCase.ConvertName(value.ToString()), static value => (object)value);
        return new(name, string.Join(" or ", values.Keys.Select(static word => $"'{word}'")), (text, _) => values.GetValueOrDefault(text));
    }

    /// <summary>A length for each axis in metres, as <c>[x, y, z]</c>, for <see cref="CommandCall.TryGetPoint"/>.</summary>
    internal static CommandParameter Lengths(string name) => new(
        name, "three lengths [x, y, z] of 0 or more", static (text, _) => PointText.TryRead(text, out Vector3 lengths) && lengths is { X: >= 0, Y: >= 0, Z: >= 0 } ? lengths : null);

    /// <summary>A text that is not checked, for <see cref="CommandCall.GetText"/>. For a name that something knows there is <see cref="Known"/>.</summary>
    public static CommandParameter Text(string name) => new(name, "a text", (text, _) => text);

    /// <summary>A name that something outside of the definitions knows, such as that of a talk. It is checked once all content is loaded.</summary>
    /// <param name="name">The name.</param>
    /// <param name="kind">What it names, for messages, such as "a talk".</param>
    /// <param name="isKnown">Whether there is one with the given name.</param>
    public static CommandParameter Known(string name, string kind, Func<string, bool> isKnown)
    {
        ArgumentException.ThrowIfNullOrEmpty(kind);
        ArgumentNullException.ThrowIfNull(isKnown);
        return new CommandParameter(name, kind, isKnown);
    }

    /// <param name="name">The name.</param>
    /// <param name="definitions">Where the definition with the given id is.</param>
    public static CommandParameter Definition<T>(string name, DefinitionCatalog<T> definitions)
        where T : class, IDefinition
    {
        ArgumentNullException.ThrowIfNull(definitions);
        return Definition(name, id => definitions.TryGet(id, out T? found) ? found : null);
    }

    /// <param name="name">The name.</param>
    /// <param name="find">Finds the definition with the given id, or null.</param>
    /// <param name="kind">What the definition is, for messages, such as "an attribute that grows". By default it is "a known" and the type.</param>
    public static CommandParameter Definition<T>(string name, Func<DefinitionId, T?> find, string? kind = null)
        where T : class, IDefinition
    {
        ArgumentNullException.ThrowIfNull(find);
        return new CommandParameter(
            name, kind ?? $"a known {typeof(T).Name}", (text, _) => DefinitionId.TryCreate(text, out DefinitionId id) ? find(id) : null);
    }
}

/// <param name="Formula">The formula.</param>
/// <param name="Least">As in <see cref="CommandParameter.Formula"/>.</param>
internal sealed record FormulaArgument(Formula Formula, double Least)
{
    /// <summary>What it gives, or null if that is no finite number.</summary>
    public float? Evaluate(FactScope scope) => Formula.Evaluate(scope) is var value && float.IsFinite(value) ? (float)Math.Max(Least, value) : null;
}

/// <summary>Who takes part, as content names them.</summary>
/// <param name="Role">Their role, or null for a thing.</param>
/// <param name="Thing">The name of a thing.</param>
/// <param name="TakesOrder">Whether they take an order.</param>
/// <param name="Leaves">Whether the command takes them out of the world.</param>
/// <param name="IsPresent">Whether they have to be there before, see <see cref="CommandParameter.AsPresent"/>.</param>
/// <param name="AwaitedIf">The flag with which nobody makes them for the command, see <see cref="CommandParameter.AsAwaited"/>.</param>
internal sealed record PersonName(string? Role, DefinitionId Thing, bool TakesOrder = false, bool Leaves = false, bool IsPresent = false, string? AwaitedIf = null)
{
    public PropUse Props { get; init; }

    public string Name => Role ?? Thing.Value;

    /// <param name="scope">Who has which role.</param>
    /// <param name="orCanBeMade">Whether a thing counts too that the regions make for the command.</param>
    public bool IsThere(FactScope scope, bool orCanBeMade) =>
        Role is { } role ? scope.Has(role) && scope.World.Exists(scope[role])
            : scope.World.TryFind(Thing, out _) || (orCanBeMade && !IsPresent && WorldRegions.WillBeMade(scope.World, Thing));
}

/// <summary>Whether a command takes a prop of a scene for somebody.</summary>
internal enum PropUse : byte
{
    None,
    Too,
    Only,
}
