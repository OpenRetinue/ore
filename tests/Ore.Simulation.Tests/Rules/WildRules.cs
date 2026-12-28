// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json.Serialization;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Tests.Rules;

internal sealed record WildParameters(int Actions, int Ticks = 0, SleepReasons StaysAwakeWhile = SleepReasons.None) : RuleParameters
{
    public Lifetime? Lives => Actions switch
    {
        < 4 => (Lifetime)Actions,
        < 7 => Lifetime.UntilRemoved,
        _ => null,
    };

    public bool Counts => Ticks % 2 == 1;

    public bool SleepsWhileHeld => Ticks % 3 == 1;
}

internal sealed record WalkerParameters : RuleParameters;

internal sealed record ClaimerParameters(int Actions, SleepReasons StaysAwakeWhile = SleepReasons.None) : RuleParameters
{
    /// <summary>The actions of one that holds its owner and does not sleep for it.</summary>
    public const int OnlyHolds = 6;

    public bool HoldsOwner => Actions % 5 == 1;

    public bool ClaimsBody => Actions % 3 == 1;

    public bool SleepsWhileHeld => Actions % 4 < 2;

    public bool IsImmune => Actions == 7;
}

internal sealed record StackerParameters(int Shape, int Ticks, bool IsLasting = false, bool IsShy = false) : RuleParameters
{
    public Lifetime Lives => IsLasting ? Lifetime.UntilRemoved : (Lifetime)(Shape % 4);

    public StackId Stack => new(Shape % 4 == 0 ? "some" : "other", IsPerSource: Shape % 5 == 0) { IsLine = Shape % 5 == 2 };

    public bool AlwaysKeepsBoth => Shape / 5 % 6 == 5;

    public int AnswerTo(StackerParameters present) => AlwaysKeepsBoth ? 5 : ((Shape / 5) + present.Shape) % 5;

    public int? Strength => Shape % 3 == 0 ? null : 1 + (Shape % 7);

    public bool Competes => Stack.IsLine || Strength is not null;

    public Placing PlaceIn(int choice) => Stack.IsLine ? (Placing)(choice % 4) : Placing.Replace;

    // What one of a strength adds to the life of its owner, so that the weaker one can lower it more.
    public static double LifeOf(double? strength) => strength is not { } some ? 1 : some % 2 == 0 ? some : -some;

    public bool ClaimsBody => Shape % 8 == 1;

    public bool HoldsOwner => Shape % 11 == 2;

    public bool TakesRoom => Shape % 6 == 3;

    public bool IsStoppedByBody => Shape % 9 == 4;

    public bool SleepsWhileHeld => IsShy || Shape % 4 == 1;

    public bool Counts => Ticks % 2 == 1;

    public bool HasCountingTimer => Shape % 2 == 0;

    public SleepReasons StaysAwakeWhile => (SleepReasons)(Shape / 7 % 8 < 4 ? Shape / 7 % 4 : 0);
}

internal sealed record DoerParameters(int Shape, int Ticks) : RuleParameters
{
    public bool GoesOnFor(StackerParameters order) => Shape % 3 == order.Shape % 3;
}

internal sealed record WardParameters(int Charges) : RuleParameters;

internal readonly record struct WildState(int Calls);

internal readonly record struct Gift(int Id, EntityId From, EntityId To, int Amount);

internal readonly record struct Given(int Amount);

internal enum WildTimer
{
    Slow,
    Fast,
    Other,
}

[JsonSerializable(typeof(WildState))]
[JsonSerializable(typeof(int))]
internal sealed partial class WildForms : JsonSerializerContext;
