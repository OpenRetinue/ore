// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace Ore.Content.Tests;

[TestClass]
public sealed class ContentReaderTests
{
    private enum Temper
    {
        Calm,
        VeryAngry,
    }

    private sealed record Beast(string Name, int Legs, Temper Temper = Temper.Calm, string? Sound = null);

    private abstract record Shape;

    private sealed record Circle(float Radius) : Shape;

    private sealed record Square(float Side) : Shape;

    private sealed record Drawing(Shape Shape);

    private static readonly ContentReader Reader = new();

    [TestMethod]
    public void RecordIsReadWithCommentsTrailingCommasAndNamedValues()
    {
        Beast beast = Reader.Read<Beast>(new ContentFile("beast.json", """
            {
              // a comment
              "name": "wolf", "legs": 4, "temper": "veryAngry",
            }
            """));

        Assert.AreEqual(new Beast("wolf", 4, Temper.VeryAngry), beast);
    }

    [TestMethod]
    [DataRow("{ \"name\": \"wolf\",\n  \"legs\": }", "CONTENT-SYNTAX", null, 2L, 11L)]
    [DataRow("", "CONTENT-SYNTAX", null, 1L, 1L)]
    [DataRow("{ \"name\": \"wolf\",\n  \"legs\": \"four\" }", "CONTENT-INVALID", "$.legs", 2L, 17L)]
    [DataRow("{ \"name\": \"wolf\", \"legs\": 4, \"temper\": 1 }", "CONTENT-INVALID", "$.temper", 1L, 41L)]
    public void ProblemGivesItsCodeAndPlace(string text, string code, string? jsonPath, long line, long column)
    {
        ContentProblem problem = Refused(() => Reader.Read<Beast>(new ContentFile("beast.json", text)));

        Assert.AreEqual(
            ("beast.json", code, jsonPath, line, column),
            (problem.Path, problem.Code.Value, problem.JsonPath, problem.Line!.Value, problem.Column!.Value));
        StringAssert.StartsWith(problem.ToString(), $"beast.json({line},{column}): {code}: ");
        Assert.DoesNotContain("LineNumber", problem.Message);
    }

    [TestMethod]
    public void NullRecordIsInvalid()
    {
        ContentProblem text = Refused(() => Reader.Read<Beast>(new ContentFile("beast.json", "\n null")));
        Assert.AreEqual((ContentErrors.Invalid, 2L, 2L), (text.Code, text.Line!.Value, text.Column!.Value));

        Assert.AreSame(ContentErrors.Invalid, Refused(() => Reader.Read<Beast>((JsonNode?)null, "beast.json")).Code);
    }

    [TestMethod]
    [DataRow("calm, veryAngry")]
    [DataRow("VeryAngry")]
    public void EnumerationIsReadOnlyByTheExactNameOfAMember(string name)
    {
        ContentProblem problem = Refused(() => Reader.Read<Beast>(
            new ContentFile("beast.json", $$"""{ "name": "wolf", "legs": 4, "temper": "{{name}}" }""")));

        Assert.AreEqual("$.temper", problem.JsonPath);
        Assert.Contains("calm, veryAngry", problem.Message);
    }

    [TestMethod]
    public void ParsedJsonIsReadAsTextIs()
    {
        JsonNode node = new JsonObject { ["name"] = "wolf", ["legs"] = 4 };
        Assert.AreEqual(new Beast("wolf", 4), Reader.Read<Beast>(node, "beast.json"));

        node["legs"] = "four";
        ContentProblem problem = Refused(() => Reader.Read<Beast>(node, "beast.json"));
        Assert.AreEqual(("beast.json", "$.legs", null), (problem.Path, problem.JsonPath, problem.Line));
    }

    [method: JsonConstructor]
    private readonly record struct Span(int Min, int Max)
    {
        public int Max { get; } = Max >= Min ? Max : throw new ArgumentException("The maximum is below the minimum.");

        public int Length => Max - Min;
    }

    private readonly record struct Unmarked(int Amount);

    private sealed record Holder<T>(T Held);

    [TestMethod]
    public void OptionalStructIsReadAsStrictlyAsAStruct()
    {
        Assert.AreEqual(new Span(1, 2), Read<Span>("""{ "held": { "min": 1, "max": 2 } }"""));
        Assert.IsNull(Read<Span>("""{ "held": null }"""));
        Assert.AreEqual(
            "$.held",
            Assert.ThrowsExactly<ContentException>(() => Read<Span>("""{ "held": { "min": 1 } }""")).Problem.JsonPath);
        Assert.ThrowsExactly<InvalidOperationException>(() => Read<Unmarked>("""{ "held": { "amount": 1 } }"""));

        static T? Read<T>(string text)
            where T : struct =>
            Reader.Read<Holder<T?>>(new ContentFile("a.json", text)).Held;
    }

    [TestMethod]
    [DataRow("""{ "held": { "min": 1 } }""", DisplayName = "Missing")]
    [DataRow("""{ "held": { "min": 3, "max": 2 } }""", DisplayName = "Refused by the constructor")]
    [DataRow("""{ "held": { "min": 1, "max": 2, "length": 5 } }""", DisplayName = "Computed")]
    public void StructIsReadAsStrictlyAsARecord(string text)
    {
        Assert.AreEqual(
            new Span(1, 2),
            Reader.Read<Holder<Span>>(new ContentFile("a.json", """{ "held": { "min": 1, "max": 2 } }""")).Held);

        Assert.AreSame(
            ContentErrors.Invalid, Refused(() => Reader.Read<Holder<Span>>(new ContentFile("a.json", text))).Code);
    }

    [TestMethod]
    public void StructWhoseConstructorWouldBeSkippedIsAnError() =>
        Assert.ThrowsExactly<InvalidOperationException>(
            () => Reader.Read<Holder<Unmarked>>(new ContentFile("a.json", """{ "held": { "amount": 1 } }""")));

    [TestMethod]
    public void VariantIsChosenByTheMemberRegisteredForIt()
    {
        ContentReader reader = new(Shapes());

        Drawing drawing = reader.Read<Drawing>(
            new ContentFile("drawing.json", """{ "shape": { "side": 2, "kind": "square" } }"""));

        Assert.AreEqual(new Square(2), drawing.Shape);
    }

    [TestMethod]
    [DataRow("""{ "shape": { "kind": "triangle" } }""", "'triangle' is unknown. It is misspelled, or the setup")]
    [DataRow("""{ "shape": { "side": 2 } }""", "")]
    public void UnknownOrMissingVariantIsInvalid(string text, string message)
    {
        ContentReader reader = new(Shapes());

        ContentProblem problem = Refused(() => reader.Read<Drawing>(new ContentFile("drawing.json", text)));

        Assert.AreSame(ContentErrors.Invalid, problem.Code);
        Assert.StartsWith(message, problem.Message);
    }

    // Two games in one process may register different records for the same base.
    [TestMethod]
    public void ReadersDoNotShareVariants()
    {
        Dictionary<Type, JsonPolymorphismOptions> variants = Shapes();
        ContentReader both = new(variants);
        variants[typeof(Shape)].DerivedTypes.RemoveAt(1);
        ContentReader circles = new(variants);
        ContentFile square = new("drawing.json", """{ "shape": { "kind": "square", "side": 2 } }""");

        Assert.AreEqual(new Square(2), both.Read<Drawing>(square).Shape);
        Refused(() => circles.Read<Drawing>(square));
    }

    [TestMethod]
    public void AVariantThatIsMadeInPlayIsReadOnlyWhereItWasWritten()
    {
        Dictionary<Type, JsonPolymorphismOptions> variants = Shapes();
        variants[typeof(Shape)].DerivedTypes.Add(new JsonDerivedType(typeof(Shadow), "shadow"));
        ContentReader reader = new(variants);

        ContentProblem problem = Refused(() => reader.Read<Drawing>(new ContentFile("drawing.json", """{ "shape": { "kind": "shadow", "length": 2 } }""")));

        Assert.AreEqual("Content cannot have a Shadow. The game makes it in play.", problem.Message);
        Assert.AreEqual(new Shadow(2), reader.Read<Shape>(Written(reader, new Shadow(2)), "save.json"));
    }

    private sealed record Shadow(float Length) : Shape, IOnlyInPlay;

    [TestMethod]
    public void GivenConverterIsUsed()
    {
        ContentReader reader = new(converters: [new LegsConverter()]);

        Beast beast = reader.Read<Beast>(new ContentFile("beast.json", """{ "name": "wolf", "legs": "four" }"""));

        Assert.AreEqual(4, beast.Legs);
    }

    [TestMethod]
    [DataRow(2.5f)]
    [DataRow(float.PositiveInfinity)]
    [DataRow(float.NaN)]
    public void WrittenRecordIsReadAgain(float radius)
    {
        ContentReader reader = new(Shapes());
        Circle circle = new(radius);

        Assert.AreEqual(circle, reader.Read<Shape>(Written(reader, circle), "save"));
    }

    [TestMethod]
    public void WrittenRecordThatDoesNotFitIsAProblem()
    {
        ContentReader reader = new(Shapes());

        ContentProblem problem = Refused(() => reader.Read<Square>(Written(reader, new Circle(1)), "save"));

        Assert.AreEqual("save", problem.Path);
    }

    private static JsonElement Written(ContentReader reader, Shape shape)
    {
        using MemoryStream json = new();
        using (Utf8JsonWriter writer = new(json))
        {
            reader.Write(writer, shape);
        }
        return JsonElement.Parse(json.ToArray());
    }

    private static Dictionary<Type, JsonPolymorphismOptions> Shapes() => new()
    {
        [typeof(Shape)] = new JsonPolymorphismOptions
        {
            TypeDiscriminatorPropertyName = "kind",
            DerivedTypes =
            {
                new JsonDerivedType(typeof(Circle), "circle"),
                new JsonDerivedType(typeof(Square), "square"),
            },
        },
    };

    private static ContentProblem Refused(Action read) => Assert.ThrowsExactly<ContentException>(read).Problem;

    private sealed class LegsConverter : JsonConverter<int>
    {
        public override int Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
            reader.GetString() == "four" ? 4 : throw new JsonException();

        public override void Write(Utf8JsonWriter writer, int value, JsonSerializerOptions options) =>
            throw new NotSupportedException();
    }
}
