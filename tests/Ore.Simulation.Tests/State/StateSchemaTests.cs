// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Collections.Immutable;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using Ore.Content;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Tests.State;

[TestClass]
public sealed partial class StateSchemaTests
{
    public static IEnumerable<(JsonTypeInfo Form, string Place)> LossyForms =>
    [
        (Forms.Default.HoldsIdentifier, "HoldsIdentifier.Attacker"),
        (Forms.Default.HoldsIdentifierDeeper, "HoldsIdentifierDeeper.Inner.Attacker"),
        (Forms.Default.HoldsIdentifierBehindConverter, "HoldsIdentifierBehindConverter.Target"),
        (Forms.Default.HoldsArray, "HoldsArray.Values"),
        (Forms.Default.EachHoldsIdentifier, "Each`1.Values[].Attacker"),
        (Forms.Default.EachHoldsArray, "Each`1.Values[].Values"),
        (Forms.Default.EachHasPublicField, "Each`1.Values[].Amount"),
        (Forms.Default.HasPublicField, "HasPublicField.Amount"),
        (Forms.Default.HasPrivateField, "HasPrivateField._amount"),
        (Forms.Default.HasIgnoredProperty, "HasIgnoredProperty.Amount"),
        (Forms.Default.HasUnreadableProperty, "HasUnreadableProperty.Amount"),
        (Forms.Default.HasOptionalLoss, "HasOptionalLoss.Inner.Amount"),
        (PlainForms.Default.HasVector, "HasVector.Position.X"),
        (Forms.Default.LeavesOutDefault, "LeavesOutDefault.Amount"),
        (SparseForms.Default.Inner, "Inner.Amount"),
    ];

    [TestMethod]
    [DynamicData(nameof(LossyForms))]
    public void TypeThatASaveWouldNotKeepIsRefused(JsonTypeInfo form, string place) =>
        Assert.StartsWith(place + " ", SavedFormCheck.FindLoss(form));

    [TestMethod]
    public void RefusalNamesTheKind()
    {
        StateSchemaBuilder builder = new();

        ArgumentException state = Assert.ThrowsExactly<ArgumentException>(
            () => builder.AddState("test:state", 1, Forms.Default.HoldsIdentifier));
        ArgumentException list = Assert.ThrowsExactly<ArgumentException>(
            () => builder.AddList("test:list", 1, Forms.Default.HoldsIdentifier));

        Assert.Contains("'test:state'", state.Message);
        Assert.Contains("'test:list'", list.Message);
        Assert.AreEqual(0, builder.Build().Kinds.Length);
    }

    [TestMethod]
    public void WhatLastsHoldsNobodyOfThisWorld()
    {
        StateSchemaBuilder states = new();
        AssertRefused("'test:state' cannot last: Accepted.Attacker ", () => states.AddState("test:state", 1, Forms.Default.Accepted, isLasting: true));
        AssertRefused("'test:list' cannot last: Accepted.Attacker ", () => states.AddList("test:list", 1, Forms.Default.Accepted, isLasting: true));
        AssertRefused("'test:several' cannot last: HoldsSeveral.Attackers[] ", () => states.AddState("test:several", 1, Forms.Default.HoldsSeveral, isLasting: true));
        AssertRefused("'test:each' cannot last: Each`1.Values[].Attacker ", () => states.AddState("test:each", 1, Forms.Default.EachAccepted, isLasting: true));
        states.AddState("test:left-out", 1, Forms.Default.Accepted, isLasting: true, lastsAs: static (_, _, value) => value with { Attacker = default });

        AssertRefused("'test:rule' cannot last: Accepted.Attacker ", () => Build(new Lasts<Plain>()));
        AssertRefused("'test:rule' cannot last: Follows.Whom[] ", () => Build(new LeavesOut<Follows>()));
        Build(new LeavesOut<Plain>());
        Build(new Passes());

        static void AssertRefused(string start, Action declare) => Assert.StartsWith(start, Assert.ThrowsExactly<ArgumentException>(declare).Message);

        static void Build<T>(Rule<T, Accepted> rule)
            where T : RuleParameters
        {
            RuleSchemaBuilder rules = new();
            rules.AddRule("test:rule", 1, rule, Forms.Default.Accepted);
            rules.Build(new ContentReader());
        }
    }

    [TestMethod]
    public void AcceptedTypeKeepsItsValueThroughJson()
    {
        Accepted value = new(
            "burning", DayOfWeek.Friday, new WeakId(new EntityId(3, 9)), new Vector3(0.1f, -2, float.Epsilon),
            new Quaternion(0.1f, 0.2f, 0.3f, 0.4f), new Inner(5), TimeSpan.FromSeconds(1.5))
        { Extra = 7 };

        new StateSchemaBuilder().AddState("test:accepted", 1, Forms.Default.Accepted);
        string json = JsonSerializer.Serialize(value, Forms.Default.Accepted);

        Assert.AreEqual(value, JsonSerializer.Deserialize(json, Forms.Default.Accepted));
    }

    [TestMethod]
    [DataRow("[1,2]")]
    [DataRow("[1,2,3,4]")]
    [DataRow("[1,2,null]")]
    [DataRow("{}")]
    public void VectorWithOtherThanThreeNumbersIsRefused(string json) =>
        Assert.ThrowsExactly<JsonException>(() => JsonSerializer.Deserialize(json, Forms.Default.Vector3));

    [TestMethod]
    public void NameIsDeclaredOnce()
    {
        StateSchemaBuilder builder = new();
        builder.AddFlag("test:same");

        Assert.ThrowsExactly<ArgumentException>(() => builder.AddLink("test:same", TargetRemoval.ClearLink));
    }

    [TestMethod]
    public void NothingIsDeclaredAfterTheSchemaIsBuilt()
    {
        StateSchemaBuilder builder = new();
        builder.Build();

        Assert.ThrowsExactly<InvalidOperationException>(() => builder.AddFlag("test:late"));
    }

    internal readonly record struct HoldsIdentifier(EntityId Attacker);

    internal readonly record struct HoldsIdentifierDeeper(HoldsIdentifier Inner);

    private sealed record Plain : RuleParameters;

    private sealed record Follows(IReadOnlyList<WeakId> Whom) : RuleParameters;

    private sealed class Passes : Rule<Follows, Accepted>;

    private class Lasts<T> : Rule<T, Accepted>
        where T : RuleParameters
    {
        protected internal override bool IsLasting(T parameters) => true;
    }

    private sealed class LeavesOut<T> : Lasts<T>
        where T : RuleParameters
    {
        protected internal override Accepted GetLasting(WorldView world, EntityId rule, in Accepted state) => state with { Attacker = default };
    }

    [JsonConverter(typeof(BlankConverter))]
    internal readonly record struct HoldsIdentifierBehindConverter(EntityId Target);

    internal readonly record struct HoldsArray(int[] Values);

    internal readonly record struct Each<T>(ImmutableArray<T> Values);

    internal struct HasPublicField
    {
        public int Amount;
    }

    internal readonly struct HasPrivateField(int amount)
    {
        private readonly int _amount = amount;

        public int Twice => _amount * 2;
    }

    internal record struct HasIgnoredProperty([property: JsonIgnore] int Amount);

    internal record struct LeavesOutDefault(
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] int Amount);

    internal struct HasUnreadableProperty
    {
        public int Amount { get; private set; }

        public void Raise() => Amount++;
    }

    internal readonly record struct HasOptionalLoss(HasPublicField? Inner);

    internal readonly record struct HoldsSeveral(ImmutableArray<WeakId>? Attackers);

    internal readonly record struct HasVector(Vector3 Position);

    internal readonly record struct Inner(int? Amount);

    internal readonly record struct Accepted(
        string Text, DayOfWeek Day, WeakId Attacker, Vector3 Position, Quaternion Rotation, Inner? Inner, TimeSpan Time)
    {
        public int Extra { get; init; }

        public int Twice => Extra * 2;
    }

    internal sealed class BlankConverter : JsonConverter<HoldsIdentifierBehindConverter>
    {
        public override HoldsIdentifierBehindConverter Read(
            ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => default;

        public override void Write(
            Utf8JsonWriter writer, HoldsIdentifierBehindConverter value, JsonSerializerOptions options) =>
            writer.WriteNullValue();
    }

    [JsonSourceGenerationOptions(Converters = [typeof(Vector3JsonConverter), typeof(QuaternionJsonConverter)])]
    [JsonSerializable(typeof(HoldsIdentifier))]
    [JsonSerializable(typeof(HoldsIdentifierDeeper))]
    [JsonSerializable(typeof(HoldsIdentifierBehindConverter))]
    [JsonSerializable(typeof(HoldsArray))]
    [JsonSerializable(typeof(Each<HoldsIdentifier>), TypeInfoPropertyName = "EachHoldsIdentifier")]
    [JsonSerializable(typeof(Each<HoldsArray>), TypeInfoPropertyName = "EachHoldsArray")]
    [JsonSerializable(typeof(Each<HasPublicField>), TypeInfoPropertyName = "EachHasPublicField")]
    [JsonSerializable(typeof(Each<Accepted>), TypeInfoPropertyName = "EachAccepted")]
    [JsonSerializable(typeof(HasPublicField))]
    [JsonSerializable(typeof(HasPrivateField))]
    [JsonSerializable(typeof(HasIgnoredProperty))]
    [JsonSerializable(typeof(HasUnreadableProperty))]
    [JsonSerializable(typeof(HasOptionalLoss))]
    [JsonSerializable(typeof(LeavesOutDefault))]
    [JsonSerializable(typeof(Accepted))]
    [JsonSerializable(typeof(HoldsSeveral))]
    internal sealed partial class Forms : JsonSerializerContext;

    [JsonSerializable(typeof(HasVector))]
    internal sealed partial class PlainForms : JsonSerializerContext;

    [JsonSourceGenerationOptions(DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
    [JsonSerializable(typeof(Inner))]
    internal sealed partial class SparseForms : JsonSerializerContext;
}
