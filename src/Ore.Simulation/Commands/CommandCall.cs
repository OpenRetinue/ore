// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Content;
using Ore.Simulation.Facts;
using Ore.Simulation.Regions;
using Ore.Simulation.State;

namespace Ore.Simulation.Commands;

/// <summary>A command that is given now, with what it was given.</summary>
public sealed class CommandCall
{
    private readonly Dictionary<string, object> _arguments;
    private readonly FactScope _scope;
    private readonly CommandSetting _setting;

    internal CommandCall(FactScope scope, Dictionary<string, object> arguments, CommandSetting setting) =>
        (_scope, _arguments, _setting) = (scope, arguments, setting);

    /// <summary>For whom it is done if it names nobody, such as whoever made the fire that gives it, or the default for nobody.</summary>
    public EntityId Source => _setting.Source;

    /// <summary>Who uses the ability that gives it, or the default if none does.</summary>
    internal EntityId User => _setting.User;

    /// <summary>The ability that gives it, also through a volume that the ability has made, or the default for none. A command that attaches a rule passes it on, as
    /// <see cref="Rules.Attach.Ability"/>, so that harm and healing over time train what the ability trains.</summary>
    public DefinitionId Ability => _setting.Ability;

    /// <summary>Whether an ability gives it that answers an event, such as thorns. A command that harms passes it on, as <see cref="Combat.Harm.IsReaction"/>, or
    /// two such abilities would answer each other without an end.</summary>
    public bool IsReaction => _setting.IsReaction;

    /// <summary>The share that an area leaves to whom the command is about, as <see cref="Abilities.AbilityArea.AtEdge"/> says, and 1 anywhere else. What a command does
    /// with it is up to the command.</summary>
    public float Share => _setting.Share;

    /// <summary>In how many seconds content wants the command to count, as an <c>effectTime</c> says, or null if it does not say. It is below 0 for one that is late. A command with an
    /// effect time of <see cref="GameCommands.AddEffectTime"/> is given in time for that, up to a step or two, so only one that has to meet the very step reads this.</summary>
    public float? SecondsToEffect => _setting.SecondsToEffect;

    /// <summary>The world in which the command is given, before it does anything.</summary>
    public WorldView World => _scope.World;

    /// <summary>Who was named for a parameter made by <see cref="CommandParameter.Somebody"/> or <see cref="CommandParameter.Place"/>, or whose turn it is with <see cref="CommandParameter.Several"/>.</summary>
    /// <exception cref="InvalidOperationException">There is no such parameter, nobody has that role here, or the thing is gone.</exception>
    public EntityId this[string name] => !_arguments.TryGetValue(name, out object? value) || value is not WrittenPlace { Form: PlaceForms.Name } place ? Find(Get<PersonName>(name))
        : place.FindFirst(_scope) ?? throw new InvalidOperationException($"'{place.Names.First()}' is gone.");

    /// <summary>Those of whom were named for a parameter made by <see cref="CommandParameter.Actors"/> who are there, each once and in the order in which content has them.</summary>
    /// <exception cref="InvalidOperationException">There is no such parameter.</exception>
    public IReadOnlyList<EntityId> GetAll(string name) => [.. Get<PersonNames>(name).People.Select(Find).Distinct()];

    private EntityId Find(PersonName person) => person switch
    {
        { Role: { } role } => _scope[role],
        { Thing: var thing } => World.TryFind(thing, out EntityId found) || WorldRegions.TryFindAsked(World, thing, out found) ? found : throw new InvalidOperationException($"'{thing}' is gone."),
    };

    /// <summary>Finds the name of who was named for a parameter, also of a thing that is not in the world now, and returns false if somebody with a role has none.</summary>
    /// <exception cref="InvalidOperationException">There is no such parameter, or nobody has that role here.</exception>
    public bool TryGetName(string name, out DefinitionId named)
    {
        PersonName person = Get<PersonName>(name);
        named = person.Thing;
        return person.Role is not { } role || World.TryGetName(_scope[role], out named);
    }

    /// <summary>The same for one of several.</summary>
    internal CommandCall ForOne(string name, PersonName person) =>
        new(_scope, new Dictionary<string, object>(_arguments, StringComparer.Ordinal) { [name] = person }, _setting);

    internal CommandCall ForAll(string name, IReadOnlyList<PersonName> people) =>
        new(_scope, new Dictionary<string, object>(_arguments, StringComparer.Ordinal) { [name] = new PersonNames(people) }, _setting);

    internal bool IsThere(PersonName person, bool orCanBeMade) => person.IsThere(_scope, orCanBeMade);

    internal bool HasRoleOf(PersonName person) => person.Role is null || _scope.Has(person.Role);

    /// <summary>Whether content gave an argument that it may leave out, see <see cref="CommandParameter.AsOptional"/>.</summary>
    public bool Has(string name) => _arguments.ContainsKey(name);

    /// <summary>Gives the point of a parameter made by <see cref="CommandParameter.Place"/>, and returns false if it names somebody.</summary>
    public bool TryGetPoint(string name, out Vector3 point)
    {
        Vector3? found = !_arguments.TryGetValue(name, out object? value) ? null : value is WrittenPlace place ? place.Find(_scope)?.Point : value as Vector3?;
        point = found ?? default;
        return found is not null;
    }

    /// <summary>The place of a parameter made by <see cref="CommandParameter.PlaceOnBody"/>.</summary>
    /// <exception cref="InvalidOperationException">There is no such parameter, content has left it out, or somebody whom it names is gone.</exception>
    public PlaceOnBody GetPlaceOnBody(string name) => _arguments.TryGetValue(name, out object? value) && value is Vector3 point ? new() { Point = point }
        : Get<WrittenPlace>(name).Find(_scope) ?? throw new InvalidOperationException($"Somebody in '{name}' is gone.");

    /// <summary>Gives an origin from a place and a facing: at a point it faces as is written, and at somebody or something as they do.</summary>
    /// <param name="place">The name of a parameter made by <see cref="CommandParameter.Place"/>.</param>
    /// <param name="facing">That of one made by <see cref="CommandParameter.Number(string)"/>, which can be left out and otherwise counts at each place.</param>
    /// <param name="usual">The facing at a point for which none is given.</param>
    public PlaceOrigin GetOrigin(string place, string facing, float usual)
    {
        PlaceOrigin origin = TryGetPoint(place, out Vector3 point) ? new(point, WrittenPlace.FindFacing(usual, _scope)) : PlaceOrigin.Of(World, this[place]);
        return FindNumber(facing) is { } given ? origin with { Facing = WrittenPlace.FindFacing(given, _scope) } : origin;
    }

    /// <summary>Finds who has a role where the command is given, such as whoever set a trigger off, and returns false if nobody does.</summary>
    public bool TryGetRole(string role, out EntityId who)
    {
        bool has = _scope.Has(role);
        who = has ? _scope[role] : default;
        return has;
    }

    /// <summary>The number of a parameter made by <see cref="CommandParameter.Number(string)"/> or <see cref="CommandParameter.Formula"/>.</summary>
    public float GetNumber(string name) => Get<float>(name);

    /// <summary>The number that <see cref="GetNumber"/> gives, or null if content has left it out.</summary>
    /// <exception cref="InvalidOperationException">The parameter is of another kind.</exception>
    public float? FindNumber(string name) => Has(name) ? GetNumber(name) : null;

    /// <summary>That of a parameter made by <see cref="CommandParameter.Range"/>, or null if content has left it out.</summary>
    internal NumberRange? GetRange(string name) => Has(name) ? Get<NumberRange>(name) : null;

    /// <summary>That of a parameter made by <see cref="CommandParameter.InItsForm{T}"/>, or null if content has left it out.</summary>
    internal T? FindValue<T>(string name)
        where T : class => Has(name) ? Get<T>(name) : null;

    /// <summary>The answer of a parameter made by <see cref="CommandParameter.Flag"/>.</summary>
    public bool GetFlag(string name) => Get<bool>(name);

    /// <summary>The text of a parameter made by <see cref="CommandParameter.Text"/>.</summary>
    /// <exception cref="InvalidOperationException">There is no such parameter, or content has left it out.</exception>
    public string GetText(string name) => Get<string>(name);

    /// <summary>The text that <see cref="GetText"/> gives, or null if content has left it out.</summary>
    /// <exception cref="InvalidOperationException">The parameter is of another kind.</exception>
    public string? FindText(string name) => FindValue<string>(name);

    internal T GetOneOf<T>(string name)
        where T : struct, Enum => Get<T>(name);

    internal T? FindOneOf<T>(string name)
        where T : struct, Enum => Has(name) ? GetOneOf<T>(name) : null;

    /// <summary>The definition that was named for a parameter of the content, as by one made with <see cref="CommandParameter.Definition{T}(string, DefinitionCatalog{T})"/>.</summary>
    /// <exception cref="InvalidOperationException">There is no such parameter, it holds another kind of definition, or content has left it out.</exception>
    public T GetDefinition<T>(string name)
        where T : class, IDefinition => Get<T>(name);

    private T Get<T>(string name) => _arguments.TryGetValue(name, out object? value) && value is T found ? found
        : throw new InvalidOperationException($"The command has no parameter '{name}' of this kind.");
}
