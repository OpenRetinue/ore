// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Ore.Simulation.Facts;

namespace Ore.Simulation.State;

/// <summary>
/// Declares the kinds of state in a simulation, the engine's and the game's. A declaration fails when its values could
/// not be saved without loss, so that this shows at the start and not in a save.
/// </summary>
/// <remarks>
/// The saved form of a type comes from a <see cref="System.Text.Json.Serialization.JsonSerializerContext"/>. For
/// vectors and quaternions, give the context <see cref="Vector3JsonConverter"/> and
/// <see cref="QuaternionJsonConverter"/>.
/// </remarks>
public sealed class StateSchemaBuilder
{
    private readonly List<StateKind> _kinds = [];
    private readonly HashSet<string> _names = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<(string Prefix, Func<string, string>? CurrentNameOf)> _losable = [];
    private bool _built;

    /// <summary>Declares a state with one value for each entity that has it.</summary>
    /// <param name="name">The name in a save, unique in the schema. Put the owner first, as in
    /// <c>example:frost</c>.</param>
    /// <param name="version">The version of the saved form, 1 or more. Raise it when the type changes. A save with another version is refused.</param>
    /// <param name="savedForm">How a value is written and read.</param>
    /// <param name="dueTick">The tick at which a value falls due, or null for one that never does. It is asked each time
    /// a value is set, and must depend on the value alone.</param>
    /// <param name="isLasting">Whether it is <see cref="StateKind.IsLasting"/>.</param>
    /// <param name="lastsAs">The form in which a value lasts, such as a door at rest where it was going, or null for none if it says no more than
    /// content does. Leave out ticks and entities, which mean nothing in another world. Without it, a value lasts as it is.</param>
    /// <param name="endsWithHolder">Whether it is <see cref="StateKind.EndsWithHolder"/>.</param>
    /// <exception cref="ArgumentException">The name is taken, a value could not be saved without loss, or it lasts and holds a <see cref="WeakId"/>.</exception>
    public StateKind<T> AddState<T>(
        string name,
        int version,
        JsonTypeInfo<T> savedForm,
        Func<T, long?>? dueTick = null,
        bool isLasting = false,
        Func<WorldView, EntityId, T, T?>? lastsAs = null,
        bool endsWithHolder = false)
        where T : struct
    {
        Claim(name, version, savedForm);
        CheckThatItCanLast<T>(name, isLasting && lastsAs is null, $"Keep their name, or leave them out with '{nameof(lastsAs)}'.");
        return Add(new StateKind<T>(name, version, _kinds.Count, new ValueForm<T>(savedForm, dueTick))
        {
            IsLasting = isLasting,
            LastsAs = lastsAs,
            EndsWithHolder = endsWithHolder,
        });
    }

    /// <summary>Declares a state of the engine whose type is known to be safe, although it holds a class.</summary>
    internal StateKind<T> AddStateUnchecked<T>(string name, int version, JsonTypeInfo<T> savedForm)
        where T : struct
    {
        Claim(name);
        return Add(new StateKind<T>(name, version, _kinds.Count, new ValueForm<T>(savedForm, null)));
    }

    /// <summary>Declares a state without a value.</summary>
    /// <inheritdoc cref="AddState" path="/param[@name='name']"/>
    /// <inheritdoc cref="AddState" path="/param[@name='isLasting']"/>
    /// <exception cref="ArgumentException">The name is taken.</exception>
    public FlagKind AddFlag(string name, bool isLasting = false)
    {
        Claim(name);
        return Add(new FlagKind(name, _kinds.Count) { IsLasting = isLasting });
    }

    /// <summary>Declares a state with any number of entries for each entity.</summary>
    /// <param name="name"><inheritdoc cref="AddState" path="/param[@name='name']/node()"/></param>
    /// <param name="version"><inheritdoc cref="AddState" path="/param[@name='version']/node()"/></param>
    /// <param name="savedForm"><inheritdoc cref="AddState" path="/param[@name='savedForm']/node()"/></param>
    /// <param name="dueTick"><inheritdoc cref="AddState" path="/param[@name='dueTick']/node()"/></param>
    /// <param name="isLasting"><inheritdoc cref="AddState" path="/param[@name='isLasting']/node()"/></param>
    /// <param name="comesBackAs">What the entries that lasted come back as, such as with the ids that their definitions have today, from
    /// <see cref="Content.DefinitionCatalog{T}.WithCurrentIds"/>. Without it, they come back as they were.</param>
    /// <param name="endsWithHolder"><inheritdoc cref="AddState" path="/param[@name='endsWithHolder']/node()"/></param>
    /// <param name="memory">What becomes of it as an item moves and joins a pile, in place of <paramref name="endsWithHolder"/>. Without it, piles whose lists differ do not join.</param>
    /// <param name="withoutResets">An entry without the facts that a load resets, for a list that keeps a <see cref="Definitions.ThingRecord"/>, from
    /// <see cref="FactResets.LeaveOut(Definitions.ThingRecord)"/>.</param>
    /// <exception cref="ArgumentException">The name is taken, an entry could not be saved without loss, or it lasts and holds a <see cref="WeakId"/>.</exception>
    public ListKind<T> AddList<T>(
        string name,
        int version,
        JsonTypeInfo<T> savedForm,
        Func<T, long?>? dueTick = null,
        bool isLasting = false,
        Func<IReadOnlyList<T>, IReadOnlyList<T>>? comesBackAs = null,
        bool endsWithHolder = false,
        ItemMemory<T>? memory = null,
        Func<T, FactResets, T>? withoutResets = null)
        where T : struct
    {
        Claim(name, version, savedForm);
        CheckThatItCanLast<T>(name, isLasting, "Keep their name.");
        return Add(new ListKind<T>(name, version, _kinds.Count, new ValueForm<T>(savedForm, dueTick))
        {
            IsLasting = isLasting,
            ComesBackAs = comesBackAs,
            EntryWithoutResets = withoutResets,
            EndsWithHolder = endsWithHolder,
            Memory = memory,
        });
    }

    /// <summary>Declares a link from an entity to one other entity.</summary>
    /// <param name="name"><inheritdoc cref="AddState" path="/param[@name='name']/node()"/></param>
    /// <param name="onTargetRemoved">What happens to the link when the entity it leads to is removed.</param>
    /// <param name="refuseLoops">Whether an entity can never lead back to itself, as a bag cannot hold itself.</param>
    /// <exception cref="ArgumentException">The name is taken.</exception>
    public LinkKind AddLink(string name, TargetRemoval onTargetRemoved, bool refuseLoops = false)
    {
        Claim(name);
        return Add(new LinkKind(name, _kinds.Count, onTargetRemoved, refuseLoops));
    }

    /// <summary>Lets a save have states that are no longer declared, such as those that the content names. They are left out when it is loaded.</summary>
    /// <param name="prefix">How their names begin.</param>
    /// <param name="currentNameOf">The name of today for one that begins so in a record, or null if they keep their names.</param>
    internal void LetGo(string prefix, Func<string, string>? currentNameOf = null) => _losable.Add((prefix, currentNameOf));

    /// <summary>Finishes the schema. Nothing can be declared after it.</summary>
    public StateSchema Build()
    {
        ThrowIfBuilt();
        _built = true;
        return new StateSchema([.. _kinds], [.. _losable]);
    }

    private void Claim<T>(string name, int version, JsonTypeInfo<T> savedForm)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(version, 1);
        ArgumentNullException.ThrowIfNull(savedForm);
        if (SavedFormCheck.FindLoss(savedForm) is { } loss)
        {
            throw new ArgumentException($"'{name}' cannot be declared: {loss}", nameof(savedForm));
        }
        Claim(name);
    }

    // What lasts comes back in another world, where the same number is somebody else.
    private static void CheckThatItCanLast<T>(string name, bool lastsAsItIs, string remedy)
        where T : struct
    {
        if (lastsAsItIs && SavedFormCheck.FindWeakId(typeof(T), typeof(T).Name) is { } member)
        {
            throw new ArgumentException($"'{name}' cannot last: {member} is a {nameof(WeakId)}, which means nobody or somebody else in another world. {remedy}", nameof(name));
        }
    }

    private void Claim(string name)
    {
        ThrowIfBuilt();
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (!_names.Add(name))
        {
            throw new ArgumentException($"'{name}' is already declared.", nameof(name));
        }
    }

    private void ThrowIfBuilt()
    {
        if (_built)
        {
            throw new InvalidOperationException("The schema is already built.");
        }
    }

    private TKind Add<TKind>(TKind kind)
        where TKind : StateKind
    {
        _kinds.Add(kind);
        return kind;
    }
}
