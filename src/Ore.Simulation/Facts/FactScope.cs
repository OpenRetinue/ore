// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Diagnostics;
using System.Numerics;
using Ore.Content;
using Ore.Content.Formulas;
using Ore.Simulation.Commands;
using Ore.Simulation.State;

namespace Ore.Simulation.Facts;

/// <summary>What conditions read: the facts of a world, and who has which role. One that the game is lent while a formula is read is valid
/// only during that call.</summary>
public sealed class FactScope : IFormulaScope, IDisposable
{
    private readonly FactNames _names;
    private readonly (string Role, EntityId Who)[] _roles;
    private bool _isFree;

    /// <param name="names">The names that the conditions were read with.</param>
    /// <param name="world">The world.</param>
    /// <param name="roles">Who has which role, and who is the <see cref="FactNames.Owner"/>.</param>
    /// <exception cref="ArgumentException">There is no such role, or one is given twice.</exception>
    public FactScope(FactNames names, WorldView world, params ReadOnlySpan<(string Role, EntityId Who)> roles)
    {
        ArgumentNullException.ThrowIfNull(names);
        ArgumentNullException.ThrowIfNull(world);
        (_names, World) = (names, world);
        _roles = [.. roles];
        for (int index = 0; index < _roles.Length; index++)
        {
            string role = _roles[index].Role;
            if (!names.IsForScopes(role) || IndexOf(role) != index)
            {
                throw new ArgumentException($"'{role}' is not a role, or is given twice.", nameof(roles));
            }
        }
    }

    /// <summary>The world that the names are read from.</summary>
    public WorldView World { get; private set; }

    /// <summary>A scope without roles, from the ones that this world has finished with. Give it back with <see cref="Return"/> once the
    /// formulas are evaluated, and keep nothing of it.</summary>
    internal static FactScope Rent(FactNames names, WorldView world) => Rent(names, world, []);

    /// <inheritdoc cref="Rent(FactNames, WorldView)"/>
    internal static FactScope Rent(FactNames names, WorldView world, string role, EntityId who) => Rent(names, world, [(role, who)]);

    /// <inheritdoc cref="Rent(FactNames, WorldView)"/>
    internal static FactScope Rent(FactNames names, WorldView world, string role, EntityId who, string other, EntityId otherWho) =>
        Rent(names, world, [(role, who), (other, otherWho)]);

    /// <summary>A scope with these roles, from the ones that this world has finished with. Give it back with <c>using</c> or <see cref="Return"/> once the formulas
    /// are evaluated, and keep nothing of it. A scope that is passed on to a command, which may hold it for its callbacks, is made with the constructor, unless it is one of ORE that keeps nothing.
    /// A scope that has been returned may not be used again, and a game function that keeps one it was lent is at fault.</summary>
    public static FactScope Rent(FactNames names, WorldView world, params ReadOnlySpan<(string Role, EntityId Who)> roles)
    {
        ArgumentNullException.ThrowIfNull(names);
        ArgumentNullException.ThrowIfNull(world);
        List<FactScope> free = world.PerWorld<FreeScopes>();
        for (int index = free.Count - 1; index >= 0; index--)
        {
            FactScope scope = free[index];
            if (scope._names == names && scope.HasRoles(roles))
            {
                free.RemoveAt(index);
                (scope.World, scope._isFree) = (world, false);
                roles.CopyTo(scope._roles);
                return scope;
            }
        }
        return new FactScope(names, world, roles);
    }

    /// <summary>The value of a formula that is asked for its owner alone.</summary>
    public static float Evaluate(FactNames names, WorldView world, EntityId owner, Formula formula)
    {
        ArgumentNullException.ThrowIfNull(formula);
        using FactScope scope = Rent(names, world, FactNames.Owner, owner);
        return formula.Evaluate(scope);
    }

    /// <summary>Whether a condition holds that is asked for its owner alone.</summary>
    public static bool Holds(FactNames names, WorldView world, EntityId owner, Condition condition)
    {
        ArgumentNullException.ThrowIfNull(condition);
        using FactScope scope = Rent(names, world, FactNames.Owner, owner);
        return condition.Holds(scope);
    }

    /// <summary>Lets the world hand the scope out again. It may not be used after this, since it is then somebody else's.</summary>
    public void Return()
    {
        ThrowIfFree();
        (ReadsBase, Rank, Rule, About, Lent, AlsoLent, Point, Origin, MayLack, Drawn, _isFree) = (false, null, default, null, null, null, null, null, null, 0, true);
        World.PerWorld<FreeScopes>().Add(this);
    }

    void IDisposable.Dispose() => Return();

    private sealed class FreeScopes : List<FactScope>;

    private bool HasRoles(ReadOnlySpan<(string Role, EntityId Who)> roles)
    {
        if (_roles.Length != roles.Length)
        {
            return false;
        }
        for (int index = 0; index < roles.Length; index++)
        {
            if (_roles[index].Role != roles[index].Role)
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>Gives a role to somebody else, for a caller that asks about many and does not keep the scope.</summary>
    internal void Rebind(string role, EntityId who) => _roles[IndexOf(role)] = (role, who);

    /// <summary>Whether each name gives its base value, if it has one.</summary>
    internal bool ReadsBase { get; set; }

    /// <summary>Whether each name that reads a role which nobody has here is 0, whichever role it is. For a formula that is read in scopes with different roles.</summary>
    internal bool MayLackAny { get; set; }

    /// <summary>The rank that is asked for, while somebody buys one.</summary>
    internal int? Rank { get; set; }

    /// <summary>What the formula belongs to, such as an <see cref="Abilities.AbilityDefinition"/>, for a function whose answer depends on it, or null.</summary>
    public object? About { get; set; }

    /// <summary>The number from 0 to 1 that was drawn for whoever a formula of <c>prefers</c> is read about.</summary>
    public double Drawn { get; set; }

    /// <summary>A role beside those that the scope was made with, or null.</summary>
    public ILentRole? Lent { get; set; }

    /// <summary>One more beside <see cref="Lent"/>, or null.</summary>
    public ILentRole? AlsoLent { get; set; }

    /// <summary>A place on the ground that a formula can name as <c>point</c>, as in <c>distance(user, point)</c>, such as where an ability is aimed, or null for none.</summary>
    public Vector3? Point { get; set; }

    /// <summary>Where <c>[0, 0, 0]</c> lies for the places that content has written, or null for that of the level. It counts for a <see cref="WrittenPlace"/>, not for <see cref="Point"/>.</summary>
    public PlaceOrigin? Origin { get; set; }

    /// <summary>The rule whose formula is read, such as for what the modifier that gave it rolled.</summary>
    internal EntityId Rule { get; set; }

    /// <summary>A role that may be nobody or somebody who is gone, such as who killed. Each name that reads it is 0 then. It is for a formula that is read later than whoever
    /// has the role is sure to be there; otherwise ask <see cref="Has"/> and leave the formula out.</summary>
    public string? MayLack { get; set; }

    /// <summary>Who has a role.</summary>
    /// <exception cref="InvalidOperationException">Nobody has it here. <see cref="FactNames.RolesIn(Condition)"/> finds that when loading.</exception>
    public EntityId this[string role] => IndexOf(role) is >= 0 and int index ? _roles[index].Who
        : Lent is { } lent && lent.Role == role ? lent.Who
        : AlsoLent is { } other && other.Role == role ? other.Who
        : throw new InvalidOperationException($"Nobody has the role '{role}' here.");

    /// <summary>The value that a name has in a condition: that of a fact, or what the game reads for it.</summary>
    /// <exception cref="KeyNotFoundException">There is no such name.</exception>
    /// <exception cref="InvalidOperationException">Nobody has its role.</exception>
    public float Read(string name) => _names.IndexOf(name) is { } variable ? _names.Read(variable, this)
        : throw new KeyNotFoundException($"There is no name '{name}'.");

    /// <summary>What a function of the game says about a definition.</summary>
    /// <exception cref="KeyNotFoundException">There is no such function.</exception>
    /// <param name="function">The function.</param>
    /// <param name="argument">What it is asked about.</param>
    /// <param name="second">What comes second, for a function of two.</param>
    public float Ask(string function, IDefinition argument, IDefinition? second = null) =>
        _names.IndexOfFunction(function) is { } index ? _names.Read(index, argument, second, this)
        : throw new KeyNotFoundException($"There is no function '{function}'.");

    /// <summary>Whether somebody has a role, or whether there is a <see cref="Point"/>, by its name.</summary>
    public bool Has(string role) => IndexOf(role) >= 0 || Lent?.Role == role || AlsoLent?.Role == role || HasPoint(role);

    /// <summary>Whether somebody has a role and is still there. One that is lent can be nobody, such as the harm of a blow, and is there all the same.</summary>
    public bool IsThere(string role) => HasPoint(role) || (Has(role) && (World.Exists(this[role]) || (IndexOf(role) < 0 && this[role] == default)));

    private bool HasPoint(string role) => Point is not null && role == PlaceName.Point;

    float IFormulaScope.ValueOf(int variable)
    {
        ThrowIfFree();
        return Lacks(variable) ? 0 : ReadsBase && _names.HasBase(variable) ? _names.ReadBase(variable, this) : _names.Read(variable, this);
    }

    float IFormulaScope.BaseOf(int variable)
    {
        ThrowIfFree();
        return Lacks(variable) ? 0 : _names.ReadBase(variable, this);
    }

    float IFormulaScope.ValueOf(int functionIndex, IDefinition argument)
    {
        ThrowIfFree();
        return LacksForFunction(functionIndex) ? 0 : _names.Read(functionIndex, argument, null, this);
    }

    float IFormulaScope.ValueOf(int functionIndex, IDefinition first, IDefinition second)
    {
        ThrowIfFree();
        return LacksForFunction(functionIndex) ? 0 : _names.Read(functionIndex, first, second, this);
    }

    private bool Lacks(int variable) =>
        (MayLack is { } role && !World.Exists(this[role]) && _names.ReadsRole(variable, role)) || (MayLackAny && _names.ReadsRoleNotIn(variable, this));

    private bool LacksForFunction(int function) =>
        (MayLack is { } role && !World.Exists(this[role]) && _names.FunctionReadsRole(function, role)) || (MayLackAny && _names.FunctionReadsRoleNotIn(function, this));

    // Once given back it may already be lent to somebody else, whose roles a late reader would get.
    [Conditional("DEBUG")]
    private void ThrowIfFree()
    {
        if (_isFree)
        {
            throw new InvalidOperationException("The scope has been given back.");
        }
    }

    private int IndexOf(string role)
    {
        ThrowIfFree();
        for (int index = 0; index < _roles.Length; index++)
        {
            if (_roles[index].Role == role)
            {
                return index;
            }
        }
        return -1;
    }
}
