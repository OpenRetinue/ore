// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Diagnostics.CodeAnalysis;
using System.Text.Json.Serialization;
using Ore.Content.References;

namespace Ore.Content;

/// <summary>
/// A reference from a record to a definition of the kind <typeparamref name="T"/>, written in JSON as the id alone. A
/// <see cref="ContentCatalog"/> gives it the definition when it reads the record. Two references with the same id are
/// equal.
/// </summary>
[JsonConverter(typeof(DefinitionReferenceJsonConverterFactory))]
public sealed class DefinitionReference<T> : IDefinitionReference, IEquatable<DefinitionReference<T>>
    where T : class, IDefinition
{
    private readonly Func<T, string?>? _check;
    private T? _definition;

    /// <summary>A reference to a definition at hand, for a record made in code.</summary>
    public DefinitionReference(T definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        Id = definition.Id;
        _definition = definition;
    }

    internal DefinitionReference(DefinitionId id, Func<T, string?>? check = null) => (Id, _check) = (id, check);

    /// <summary>The id of the definition that is referred to.</summary>
    public DefinitionId Id { get; private set; }

    /// <summary>The definition.</summary>
    /// <exception cref="InvalidOperationException">There is none: the catalog reported a problem, or no catalog read the
    /// record.</exception>
    public T Definition => _definition
        ?? throw new InvalidOperationException($"The reference to the {typeof(T).Name} '{Id}' has no definition.");

    Type IDefinitionReference.Kind => typeof(T);

    IDefinition IDefinitionReference.Definition => Definition;

    /// <summary>Gets the definition, or returns false when there is none.</summary>
    public bool TryGet([NotNullWhen(true)] out T? definition) => (definition = _definition) is not null;

    void IDefinitionReference.Resolve(IDefinition definition) => _definition = (T)definition;

    void IDefinitionReference.Rename(IDefinition definition) => (Id, _definition) = (definition.Id, (T)definition);

    bool IDefinitionReference.HasCheck => _check is not null;

    string? IDefinitionReference.FindFault() => _check is not null && _definition is not null ? _check(_definition) : null;

    /// <summary>Two references are equal when their ids are, whether or not the definition has been given.</summary>
    public bool Equals(DefinitionReference<T>? other) => other is not null && Id == other.Id;

    /// <summary>Two references are equal when their ids are.</summary>
    public override bool Equals(object? obj) => Equals(obj as DefinitionReference<T>);

    /// <summary>The hash of the id.</summary>
    public override int GetHashCode() => Id.GetHashCode();

    /// <summary>The id as text.</summary>
    public override string ToString() => Id.Value;
}
