// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Ore.Simulation.State;

namespace Ore.Simulation.Tests.State;

[TestClass]
public sealed partial class SaveTests
{
    // The entities 0:1 and 1:2, as they are written in a save.
    private const string First = "4294967296";
    private const string Second = "8589934593";

    [TestMethod]
    [DataRow("'test:number':{'version':3,'values':[]}", "cannot read", DisplayName = "Newer version")]
    [DataRow("'test:number':{'version':1,'values':[]}", "cannot read", DisplayName = "Older version")]
    [DataRow("'test:other':{'version':1,'values':[]}", "not declared", DisplayName = "Unknown name")]
    [DataRow("'test:number':{'version':2,'lists':[]}", "'test:number'", DisplayName = "Another sort of state")]
    [DataRow("'test:number':{'version':2,'values':[[77,1]]}", "not in the save", DisplayName = "State of no entity")]
    [DataRow("'test:number':{'version':2,'values':[[A,1],[A,2]]}", "twice", DisplayName = "Two values")]
    [DataRow("'test:list':{'version':1,'lastKey':1,'lists':[[77,[1,5]]]}", "not in the save", DisplayName = "List of no entity")]
    [DataRow("'test:list':{'version':1,'lastKey':1,'lists':[[A,[2,5]]]}", "never issued", DisplayName = "Key above the last")]
    [DataRow("'test:list':{'version':1,'lastKey':1,'lists':[[A,[0,5]]]}", "never issued", DisplayName = "No key")]
    [DataRow("'test:list':{'version':1,'lastKey':1,'lists':[[A,[1,5]],[B,[1,5]]]}", "used twice", DisplayName = "Key used twice")]
    [DataRow("'test:holder':{'version':1,'links':[[A,77]]}", "not in the save", DisplayName = "Link to no entity")]
    [DataRow("'test:holder':{'version':1,'links':[[77,A]]}", "not in the save", DisplayName = "Link of no entity")]
    [DataRow("'test:holder':{'version':1,'links':[[A,B],[B,A]]}", "leads back", DisplayName = "Loop")]
    public void SaveThatCannotBeReadIsRefused(string states, string reason)
    {
        InvalidDataException error = Assert.ThrowsExactly<InvalidDataException>(
            () => EntityStore.Load(Schema(out _, out _), Save(states)));

        Assert.Contains(reason, error.Message);
    }

    [TestMethod]
    [DataRow("{'format':2,'lastSerial':0,'entities':[],'states':{}}")]
    [DataRow("{'format':1,'lastSerial':0,'entities':[],'states':{},'states':{}}")]
    [DataRow("{}")]
    [DataRow("")]
    public void TextThatIsNoSaveOfThisFormatIsRefused(string json) =>
        Assert.ThrowsExactly<InvalidDataException>(() => EntityStore.Load(Schema(out _, out _), Json(json)));

    [TestMethod]
    [DataRow("{'Amount':1}", DisplayName = "Parameter missing")]
    [DataRow("{'Amount':1,'Inner':{'Text':'a'}}", DisplayName = "Property missing in a nested type")]
    [DataRow("{'Amount':1,'Inner':{'Text':'a','Order':2},'Old':3}", DisplayName = "Member that is gone")]
    [DataRow("{'Amount':1,'Inner':{'Text':'a','Order':2,'Old':3}}", DisplayName = "Member that is gone from a nested type")]
    public void TypeThatChangedWithoutANewVersionIsRefused(string value)
    {
        StateSchemaBuilder builder = new();
        builder.AddState("test:changed", 1, BodyForms.Default.Changed);

        InvalidDataException error = Assert.ThrowsExactly<InvalidDataException>(() => EntityStore.Load(
            builder.Build(), Save($"'test:changed':{{'version':1,'values':[[A,{value}]]}}")));

        Assert.Contains("version has to be raised", error.Message);
    }

    [TestMethod]
    public void SourcesOfATargetKeepTheirOrder()
    {
        StateSchemaBuilder builder = new();
        LinkKind kind = builder.AddLink("test:target", TargetRemoval.ClearLink);
        StateSchema schema = builder.Build();
        EntityStore store = new(schema);
        EntityId target = store.Create();
        EntityId[] sources = [store.Create(), store.Create(), store.Create()];
        foreach (EntityId source in sources)
        {
            store.Link(source, kind, target);
        }
        store.Clear(sources[0], kind);
        store.Link(sources[0], kind, target);

        Assert.AreSequenceEqual(SourcesIn(store), SourcesIn(EntityStore.Load(schema, Write(store, schema))));

        List<EntityId> SourcesIn(EntityStore store)
        {
            List<EntityId> found = [];
            foreach (EntityId source in store.Sources(target, kind))
            {
                found.Add(source);
            }
            return found;
        }
    }

    [TestMethod]
    public void NumbersThatJsonDoesNotHaveAreKept()
    {
        StateSchemaBuilder builder = new();
        StateKind<Body> kind = builder.AddState("test:body", 1, BodyForms.Default.Body);
        StateSchema schema = builder.Build();
        EntityStore store = new(schema);
        EntityId entity = store.Create();
        Body body = new(
            double.NegativeInfinity, float.NaN, new Vector3(float.NaN, float.PositiveInfinity, float.NegativeInfinity));
        store.Set(entity, kind, body);

        Assert.AreEqual(body, EntityStore.Load(schema, Write(store, schema)).Get(entity, kind));
    }

    [TestMethod]
    public void ValueThatOnlyItsConstructorSetsIsKept()
    {
        StateSchemaBuilder builder = new();
        StateKind<Checked> kind = builder.AddState("test:checked", 1, BodyForms.Default.Checked);
        StateSchema schema = builder.Build();
        EntityStore store = new(schema);
        EntityId entity = store.Create();
        store.Set(entity, kind, new Checked(3, 4));

        byte[] json = Write(store, schema);

        Assert.AreEqual(new Checked(3, 4), EntityStore.Load(schema, json).Get(entity, kind));
        string withoutOne = Encoding.UTF8.GetString(json).Replace("\"Least\":3,", "", StringComparison.Ordinal);
        Assert.ThrowsExactly<InvalidDataException>(() => EntityStore.Load(schema, Encoding.UTF8.GetBytes(withoutOne)));
    }

    [TestMethod]
    public void ValueThatASaveCouldLackUnnoticedIsRefused()
    {
        StateSchemaBuilder builder = new();

        ArgumentException error = Assert.ThrowsExactly<ArgumentException>(
            () => builder.AddState("test:silent", 1, BodyForms.Default.Silent));

        Assert.Contains("Silent.Most has a default", error.Message);
    }

    private static byte[] Write(EntityStore store, StateSchema schema)
    {
        StateSnapshot snapshot = new(schema);
        store.CopyTo(snapshot);
        using MemoryStream json = new();
        using (Utf8JsonWriter writer = new(json))
        {
            snapshot.Write(writer);
        }
        return json.ToArray();
    }

    private static StateSchema Schema(out StateKind<int> number, out ListKind<int> list)
    {
        StateSchemaBuilder builder = new();
        number = builder.AddState("test:number", 2, NumberForms.Default.Int32);
        list = builder.AddList("test:list", 1, NumberForms.Default.Int32);
        builder.AddLink("test:holder", TargetRemoval.RemoveSource, refuseLoops: true);
        return builder.Build();
    }

    private static byte[] Save(string states) => Json(string.Create(
        CultureInfo.InvariantCulture, $"{{'format':1,'lastSerial':2,'entities':[A,B],'states':{{{states}}}}}"));

    // A test is easier to read with single quotes.
    private static byte[] Json(string text) => Encoding.UTF8.GetBytes(text
        .Replace("[A", "[" + First, StringComparison.Ordinal).Replace(",A", "," + First, StringComparison.Ordinal)
        .Replace("[B", "[" + Second, StringComparison.Ordinal).Replace(",B", "," + Second, StringComparison.Ordinal)
        .Replace('\'', '"'));

    internal readonly record struct Body(double Depth, float Heat, Vector3 Position);

    [method: JsonConstructor]
    internal readonly record struct Checked(int Least, int Most)
    {
        public int Least { get; } = Least;

        public int Most { get; } = Math.Max(Least, Most);
    }

    [method: JsonConstructor]
    internal readonly record struct Silent(int Least, int Most = 9)
    {
        public int Least { get; } = Least;

        public int Most { get; } = Most;
    }

    internal readonly record struct Changed(int Amount, Inner Inner)
    {
        public int Twice => Amount * 2;
    }

    internal record struct Inner(string Text)
    {
        public int Order { get; set; }
    }

    [JsonSourceGenerationOptions(Converters = [typeof(Vector3JsonConverter)])]
    [JsonSerializable(typeof(Body))]
    [JsonSerializable(typeof(Changed))]
    [JsonSerializable(typeof(Checked))]
    [JsonSerializable(typeof(Silent))]
    internal sealed partial class BodyForms : JsonSerializerContext;
}
