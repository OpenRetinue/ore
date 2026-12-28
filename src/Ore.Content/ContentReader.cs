// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using System.Text.RegularExpressions;
using Ore.Content.Inheritance;
using Ore.Content.Reading;
using Ore.Content.References;

namespace Ore.Content;

/// <summary>
/// Reads records from JSON with .NET's strict options: an unknown, missing or repeated member is a problem. Comments
/// and trailing commas are allowed, and member and enumeration names are in camel case. A parameter of a record may be left
/// out when it has a default or may be null, and then has the default or null. A property may be left out unless it is
/// <c>required</c>.
/// </summary>
/// <remarks>
/// <para>One record gives one problem at most, because reading stops at its first fault.</para>
/// <para>A record refuses a value by throwing an <see cref="ArgumentException"/> in its constructor. A struct with
/// parameters has to mark its constructor with <see cref="JsonConstructorAttribute"/>; without it, reading throws an
/// <see cref="InvalidOperationException"/>.</para>
/// <para>A null in a list or a table is a problem unless the member allows it, as in <c>string?[]</c>. In code without nullable annotations, every
/// parameter of a class type may be null and can therefore be left out. A number too large for its type is read as infinity.</para>
/// <para>Definitions are read on several threads at once, so converters and the constructors of records must not change
/// anything that they share.</para>
/// </remarks>
public sealed partial class ContentReader
{
    internal static readonly JsonReaderOptions TextOptions =
        new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

    internal static readonly JsonDocumentOptions DocumentOptions =
        new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

    private readonly JsonSerializerOptions _options;

    // For what Write wrote. A record in play can hold infinity, for which JSON has no number.
    private readonly JsonSerializerOptions _writtenOptions;
    private readonly Dictionary<Type, string?> _unfit = [];
    private readonly SharedTextJsonConverter _texts = new();
    private readonly SharedValueJsonConverter _values = new();

    /// <summary>Finds the references in the records this reads.</summary>
    internal ReferenceWalk References { get; }

    /// <param name="variants">For each base record, the records that may stand in its place and the member whose value
    /// names them. Each reader has its own, and the options given here are copied.</param>
    /// <param name="converters">Converters for types that JSON has no form for.</param>
    public ContentReader(
        IReadOnlyDictionary<Type, JsonPolymorphismOptions>? variants = null,
        IEnumerable<JsonConverter>? converters = null)
    {
        DefaultJsonTypeInfoResolver resolver = new();
        resolver.Modifiers.Add(RefuseWhatJsonWouldSkip);
        resolver.Modifiers.Add(LetNullableParametersBeLeftOut);
        if (variants is not null)
        {
            Dictionary<Type, JsonPolymorphismOptions> own =
                variants.ToDictionary(entry => entry.Key, entry => Copy(entry.Value));
            resolver.Modifiers.Add(type =>
            {
                if (own.TryGetValue(type.Type, out JsonPolymorphismOptions? registered))
                {
                    type.PolymorphismOptions = Copy(registered);
                }
            });
        }
        _options = new JsonSerializerOptions(JsonSerializerOptions.Strict)
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            ReadCommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
            AllowOutOfOrderMetadataProperties = true,
            TypeInfoResolver = resolver,
        };
        foreach (JsonConverter converter in converters ?? [])
        {
            _options.Converters.Add(converter);
        }
        _options.Converters.Add(new ShortFormJsonConverterFactory());
        _options.Converters.Add(new EnumNameConverter());
        _options.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false));
        _writtenOptions = new JsonSerializerOptions(_options);
        _options.Converters.Insert(0, new OnlyInPlayJsonConverterFactory());
        _options.Converters.Add(_texts);
        _options.Converters.Add(_values);
        _options.TypeInfoResolver = resolver.WithAddedModifier(RefuseWhatIsMadeInPlay);
        _options.MakeReadOnly();
        _writtenOptions.NumberHandling |= JsonNumberHandling.AllowNamedFloatingPointLiterals;
        _writtenOptions.MakeReadOnly();
        References = new ReferenceWalk(_options);
    }

    /// <summary>Lets go of what serves to read equal texts and values as one object.</summary>
    internal void ForgetShared()
    {
        _texts.Forget();
        _values.Forget();
    }

    /// <summary>The record a file holds.</summary>
    /// <exception cref="ContentException">The text is not JSON or does not fit the record.</exception>
    public T Read<T>(ContentFile source)
        where T : class
    {
        byte[] text = Encoding.UTF8.GetBytes(source.Text);
        try
        {
            T record = JsonSerializer.Deserialize<T>(text, _options)
                ?? throw new ContentException(Null(source.Path, TextPlace.OfFirstToken(text, TextOptions), "$"));
            return References.FindNullEntry(record, typeof(T)) is { } at
                ? throw new ContentException(EntryOf(source).Problem(ContentErrors.Invalid, NullEntry, at)) : record;
        }
        catch (Exception error) when (IsUnfit(error))
        {
            TextPlace start = error is JsonException ? default : TextPlace.OfFirstToken(text, TextOptions);
            throw new ContentException(
                SyntaxProblem(source.Path, text) ?? InsideAConverter(EntryOf(source), error) ?? Invalid(source.Path, error, start, "$"), error);
        }
    }

    /// <summary>The record that already parsed JSON holds. Problems give the value at fault but no line.</summary>
    /// <param name="node">The JSON; null is JSON's own null.</param>
    /// <param name="path">The file it came from, for messages.</param>
    /// <exception cref="ContentException">The JSON does not fit the record.</exception>
    public T Read<T>(JsonNode? node, string path)
        where T : class
    {
        try
        {
            return WithoutNullEntry(node?.Deserialize<T>(_options) ?? throw new ContentException(Null(path, null, "$")), path);
        }
        catch (Exception error) when (IsUnfit(error))
        {
            throw new ContentException(Invalid(path, error, null, "$"), error);
        }
    }

    /// <summary>Writes a record for <see cref="Read{T}(JsonElement, string)"/>, such as into a save. A reference is written
    /// as its id.</summary>
    /// <typeparam name="T">The type it will be read as, which is the base record for one that has variants.</typeparam>
    /// <exception cref="NotSupportedException">The record is of a type that is not registered as a variant.</exception>
    public void Write<T>(Utf8JsonWriter writer, T record)
        where T : class =>
        JsonSerializer.Serialize(writer, record, _writtenOptions);

    /// <summary>The first member of a record that <see cref="Write"/> would lose, as a sentence, or null when there is none. One that
    /// is marked with <see cref="JsonIgnoreAttribute"/> is left out on purpose.</summary>
    public string? FindLoss(Type record)
    {
        ArgumentNullException.ThrowIfNull(record);
        return new WrittenFormCheck(_writtenOptions, _unfit).FindLoss(record, record.Name);
    }

    /// <summary>The path of the first member of a record that is <see cref="IOnlyInPlay"/>, and so means nothing in another world, or null when there is none.</summary>
    /// <exception cref="NotSupportedException">A member has no form in JSON, which <see cref="FindLoss"/> tells.</exception>
    public string? FindOnlyInPlay(Type record)
    {
        ArgumentNullException.ThrowIfNull(record);
        return new OnlyInPlayCheck(_writtenOptions).Find(record, record.Name);
    }

    /// <summary>The record that <see cref="Write"/> wrote. Its references get their definitions from
    /// <see cref="ContentCatalog.Resolve{T}(T, string, ICollection{ContentProblem})"/>.</summary>
    /// <param name="json">The JSON.</param>
    /// <param name="path">Where it came from, for messages.</param>
    /// <exception cref="ContentException">The JSON does not fit the record.</exception>
    public T Read<T>(JsonElement json, string path)
        where T : class
    {
        try
        {
            return json.Deserialize<T>(_writtenOptions) ?? throw new ContentException(Null(path, null, "$"));
        }
        catch (Exception error) when (IsUnfit(error))
        {
            throw new ContentException(Invalid(path, error, null, "$"), error);
        }
    }

    /// <summary>The entries of a file that holds a list. What is wrong with the file is added to
    /// <paramref name="problems"/>.</summary>
    internal static List<ContentEntry> ReadEntries(ContentFile source, List<ContentProblem> problems)
    {
        List<ContentEntry> entries = [];
        byte[] text = Encoding.UTF8.GetBytes(source.Text);
        if (SyntaxProblem(source.Path, text) is { } syntax)
        {
            problems.Add(syntax);
            return entries;
        }
        Utf8JsonReader reader = new(text, TextOptions);
        reader.Read();
        if (reader.TokenType != JsonTokenType.StartArray)
        {
            problems.Add(Problem(
                source.Path, "The file is not a list.", TextPlace.OfFirstToken(text, TextOptions), "$"));
            return entries;
        }
        TextPlace start = default;
        for (int index = 0; reader.Read() && reader.TokenType != JsonTokenType.EndArray; index++)
        {
            start = start.MovedTo(text, (int)reader.TokenStartIndex);
            reader.Skip();
            entries.Add(new ContentEntry(
                source.Path, $"$[{index}]", text.AsMemory(start.Index..(int)reader.BytesConsumed), start));
        }
        return entries;
    }

    /// <summary>A whole file as one entry.</summary>
    internal static ContentEntry EntryOf(ContentFile source) =>
        new(source.Path, "$", Encoding.UTF8.GetBytes(source.Text), default);

    /// <summary>The JSON of an entry.</summary>
    /// <exception cref="JsonException">A member is repeated.</exception>
    internal static JsonElement BodyOf(ContentEntry entry) =>
        JsonElement.Parse(entry.Text.Span, DocumentOptions with { AllowDuplicateProperties = false });

    /// <summary>The record that merged values hold. Problems give the value at fault but no line.</summary>
    /// <exception cref="ContentException">The values do not fit the record.</exception>
    internal T Read<T>(ReadOnlySpan<byte> values, string path)
        where T : class
    {
        try
        {
            return WithoutNullEntry(
                JsonSerializer.Deserialize<T>(values, _options) ?? throw new ContentException(Null(path, null, "$")), path);
        }
        catch (Exception error) when (IsUnfit(error))
        {
            throw new ContentException(Invalid(path, error, null, "$"), error);
        }
    }

    /// <summary>The record an entry holds, or null when it does not fit, which is added to
    /// <paramref name="problems"/>.</summary>
    internal T? ReadEntry<T>(ContentEntry entry, List<ContentProblem> problems)
        where T : class
    {
        try
        {
            T? record = JsonSerializer.Deserialize<T>(entry.Text.Span, _options);
            if (record is null)
            {
                problems.Add(Null(entry.Path, entry.Start, entry.JsonPath));
            }
            else if (References.FindNullEntry(record, typeof(T)) is { } at)
            {
                problems.Add(entry.Problem(ContentErrors.Invalid, NullEntry, at));
                return null;
            }
            return record;
        }
        catch (Exception error) when (IsUnfit(error))
        {
            problems.Add(InsideAConverter(entry, error) ?? Invalid(entry.Path, error, entry.Start, entry.JsonPath));
            return null;
        }
    }

    /// <summary>Whether a record refers to a definition, so that it needs <see cref="ContentCatalog.Resolve{T}(T, string, ICollection{ContentProblem})"/> before it is used.</summary>
    public bool HasReference<T>(T record)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(record);
        bool found = false;
        References.Visit(record, typeof(T), (_, _) => found = true);
        return found;
    }

    /// <summary>How JSON fills a type. For a record with a short form that is its long form.</summary>
    internal static JsonTypeInfo InfoOf(JsonSerializerOptions options, Type type) =>
        options.GetTypeInfo(type) is { Converter: IHasShortForm form } ? form.Record : options.GetTypeInfo(type);

    /// <summary>Adds what the types of the members in a record say of how they merge.</summary>
    internal void AddMarks(MergeMarks marks, Type record) => AddMarks(marks, record, "", []);

    private void AddMarks(MergeMarks marks, Type type, string path, HashSet<Type> around)
    {
        type = Nullable.GetUnderlyingType(type) ?? type;
        if (!around.Add(type))
        {
            return;
        }
        JsonTypeInfo info = InfoOf(_options, type);
        if (info.Kind == JsonTypeInfoKind.Dictionary)
        {
            AddMarksOf(info.ElementType!, _options.GetTypeInfo(info.ElementType!).Converter, MergeMarks.AnyKey);
        }
        else if (info.Kind == JsonTypeInfoKind.Object)
        {
            foreach (JsonPropertyInfo member in info.Properties)
            {
                if (member.AttributeProvider?.IsDefined(typeof(NullHasMeaningAttribute), inherit: true) == true)
                {
                    marks.At(path + member.Name).KeepsNull = true;
                }
                AddMarksOf(member.PropertyType, member.CustomConverter ?? _options.GetTypeInfo(member.PropertyType).Converter, member.Name);
            }
        }
        around.Remove(type);

        void AddMarksOf(Type member, JsonConverter converter, string name)
        {
            if ((converter is IHasShortForm form ? form.Record.Type : converter.GetType()).GetCustomAttribute<ShortFormAttribute>() is { } alone)
            {
                marks.At(path + name).ShortFor = alone.Member;
            }
            AddMarks(marks, member, $"{path}{name}.", around);
        }
    }

    /// <summary>Whether a record has the member at a path such as <c>stats.skills</c>, where
    /// <see cref="MergeMarks.AnyKey"/> stands for every key of a table.</summary>
    internal bool HasMember(Type record, string path)
    {
        Type? type = record;
        foreach (string name in path.Split('.'))
        {
            JsonTypeInfo info = InfoOf(_options, Nullable.GetUnderlyingType(type) ?? type);
            type = info.Kind switch
            {
                JsonTypeInfoKind.Object => info.Properties.FirstOrDefault(member => member.Name == name)?.PropertyType,
                JsonTypeInfoKind.Dictionary when name == MergeMarks.AnyKey => info.ElementType,
                _ => null,
            };
            if (type is null)
            {
                return false;
            }
        }
        return true;
    }

    private static void RefuseWhatIsMadeInPlay(JsonTypeInfo type)
    {
        if (type.Kind == JsonTypeInfoKind.Object && typeof(IOnlyInPlay).IsAssignableFrom(type.Type))
        {
            type.OnDeserializing = made => throw new JsonException($"Content cannot have a {made.GetType().Name}. The game makes it in play.");
        }
    }

    // .NET ignores a member that it cannot set, and calls the constructor of a struct only when an attribute names it.
    // Either would lose what the content says without a problem.
    private static void RefuseWhatJsonWouldSkip(JsonTypeInfo type)
    {
        if (type.Kind != JsonTypeInfoKind.Object)
        {
            return;
        }
        // JSON asks for the struct inside a nullable one by itself.
        if (type.Type.IsValueType && Nullable.GetUnderlyingType(type.Type) is null
            && type.Properties.All(member => member.AssociatedParameter is null)
            && type.Type.GetConstructors().Any(constructor => constructor.GetParameters().Length > 0))
        {
            throw new InvalidOperationException(
                $"JSON would skip the constructor of the struct {type.Type}. Mark the constructor with [JsonConstructor].");
        }
        for (int index = type.Properties.Count - 1; index >= 0; index--)
        {
            if (type.Properties[index] is { Set: null, AssociatedParameter: null })
            {
                type.Properties.RemoveAt(index);
            }
        }
    }

    // .NET's strict options ask for every parameter without a default. In a definition that inherits, null removes a
    // member, so a member that may be null has to read the same when it is absent.
    private static void LetNullableParametersBeLeftOut(JsonTypeInfo type)
    {
        foreach (JsonPropertyInfo member in type.Properties)
        {
            if (member.AssociatedParameter is { IsNullable: true })
            {
                member.IsRequired = false;
            }
        }
    }

    private static JsonPolymorphismOptions Copy(JsonPolymorphismOptions options)
    {
        JsonPolymorphismOptions copy = new()
        {
            TypeDiscriminatorPropertyName = options.TypeDiscriminatorPropertyName,
            IgnoreUnrecognizedTypeDiscriminators = options.IgnoreUnrecognizedTypeDiscriminators,
            UnknownDerivedTypeHandling = options.UnknownDerivedTypeHandling,
        };
        foreach (JsonDerivedType derived in options.DerivedTypes)
        {
            copy.DerivedTypes.Add(derived);
        }
        return copy;
    }

    private const string NullEntry = "An entry of a list or a table cannot be null.";

    private T WithoutNullEntry<T>(T record, string path)
        where T : class =>
        References.FindNullEntry(record, typeof(T)) is { } at ? throw new ContentException(Problem(path, NullEntry, null, at)) : record;

    private static ContentProblem Null(string path, TextPlace? at, string jsonPath) =>
        Problem(path, "The record is null.", at, jsonPath);

    private static ContentProblem Problem(string path, string message, TextPlace? at, string? jsonPath) => new()
    {
        Path = path,
        Code = ContentErrors.Invalid,
        Message = message,
        JsonPath = jsonPath,
        Line = at?.Line + 1,
        Column = at?.Column + 1,
    };

    // .NET ends its messages with the place in its own count, which differs from the one in the problem.
    internal static string MessageOf(Exception error)
    {
        string message = PlaceInMessage.Replace(error.Message, "");
        return UnknownKind.Match(message) is { Success: true } unknown
            ? $"'{unknown.Groups["name"].Value}' is unknown. It is misspelled, or the setup of the game lacks the call that adds it."
            : message;
    }

    [GeneratedRegex(@" (?:Path: .* \| )?LineNumber: \d+ \| BytePositionInLine: \d+\.$")]
    private static partial Regex PlaceInMessage { get; }

    [GeneratedRegex(@"^Read unrecognized type discriminator id '(?<name>.*)'\.$")]
    private static partial Regex UnknownKind { get; }

    // An ArgumentException is a record refusing a value in its constructor. Any other exception is a program error.
    private static bool IsUnfit(Exception error) =>
        error is JsonException or NotSupportedException or ArgumentException;

    // The serializer reports broken text and an unfit value alike, so text that failed is read again without a record.
    private static ContentProblem? SyntaxProblem(string path, byte[] text)
    {
        Utf8JsonReader reader = new(text, TextOptions);
        try
        {
            while (reader.Read())
            {
                if (reader.ValueIsEscaped)
                {
                    // Refuses half of a surrogate pair, which the syntax of JSON allows.
                    reader.GetString();
                }
            }
            return null;
        }
        catch (InvalidOperationException error)
        {
            TextPlace place = default(TextPlace).MovedTo(text, (int)reader.TokenStartIndex);
            return Problem(path, error.Message, place, null) with { Code = ContentErrors.Syntax };
        }
        catch (JsonException error)
        {
            return new ContentProblem
            {
                Path = path,
                Code = ContentErrors.Syntax,
                Message = MessageOf(error),
                Line = error.LineNumber + 1,
                Column = error.BytePositionInLine + 1,
            };
        }
    }

    // JSON knows the line of the member alone, so the place is that of the value at fault.
    private static ContentProblem? InsideAConverter(ContentEntry entry, Exception error) =>
        error is JsonException { InnerException: JsonException } json ? entry.Problem(ContentErrors.Invalid, MessageOf(json), NestedJson.PathOf(json)) : null;

    // The serializer counts lines and the JSON path from the value it was given, which starts at `start`. Other
    // exceptions have no place, so the problem is where that value starts.
    private static ContentProblem Invalid(string path, Exception error, TextPlace? start, string jsonPath)
    {
        JsonException? json = error as JsonException;
        string at = json is null ? jsonPath : jsonPath + NestedJson.PathOf(json)[1..];
        if (start is not { } origin)
        {
            return Problem(path, MessageOf(error), null, at);
        }
        long line = json?.LineNumber ?? 0;
        long column = (line == 0 ? origin.Column : 0) + (json?.BytePositionInLine ?? 0);
        return Problem(path, MessageOf(error), origin with { Line = origin.Line + line, Column = column }, at);
    }
}
