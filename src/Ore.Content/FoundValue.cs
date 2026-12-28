// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content.References;

namespace Ore.Content;

/// <summary>A value that <see cref="ContentCatalog.FindAll"/> found.</summary>
public readonly record struct FoundValue<T>
    where T : class
{
    private readonly IndexedRecord _record;
    private readonly int _place;

    internal FoundValue(T value, IndexedRecord record, int place) => (Value, _record, _place) = (value, record, place);

    /// <summary>The value that was found.</summary>
    public T Value { get; }

    /// <summary>Where it is in its definition, such as <c>$.rules.strong</c>.</summary>
    public string JsonPath => _record.PathOf(_place);

    /// <summary>A problem with it, where it was written. That can be in another definition, from which this one inherits.</summary>
    /// <param name="message">What is wrong, for a person to read.</param>
    /// <param name="member">The member at fault, such as <c>.kind</c>, or nothing for all of it.</param>
    /// <param name="code">The kind of problem, or null for <see cref="ContentErrors.Invalid"/>.</param>
    public ContentProblem Problem(string message, string member = "", ContentErrorCode? code = null)
    {
        string path = JsonPath;
        string at = path + member;
        DefinitionSource source = _record.Source;
        return (source.WriterOf(at) ?? source.WriterOf(path) ?? source).Entry.Problem(code ?? ContentErrors.Invalid, message, at);
    }
}
