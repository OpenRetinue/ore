// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Reflection;
using System.Text.Json;
using Ore.Content;
using Ore.Simulation.Orders;
using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <inheritdoc/>
internal class RuleDeclaration<TParameters>(
    string name,
    int version,
    Rule<TParameters> rule,
    StateKind? state,
    Func<ContentReader> reader)
    : RuleDeclaration(name, version, rule, state)
    where TParameters : RuleParameters
{
    private const string SavePath = "save";

    public override Type ParametersType => typeof(TParameters);

    public override float GetDuration(RuleParameters parameters)
    {
        float seconds = rule.GetDuration((TParameters)parameters);
        return float.IsNaN(seconds)
            ? throw new ArgumentException($"The duration of the rule '{Name}' is not a number.", nameof(parameters))
            : seconds;
    }

    public override Lifetime? GetLifetime(RuleParameters parameters) => rule.GetLifetime((TParameters)parameters);

    public override SleepReasons GetStaysAwakeWhile(RuleParameters parameters) =>
        rule.GetStaysAwakeWhile((TParameters)parameters);

    public override bool SleepsWhileHeld(RuleParameters parameters) => rule.SleepsWhileHeld((TParameters)parameters);

    public override bool IsLasting(RuleParameters parameters) => rule.IsLasting((TParameters)parameters);

    public override bool StaysEnded(RuleParameters parameters) => rule.StaysEnded((TParameters)parameters);

    public override IEnumerable<ClaimKind> GetStoppedBy(RuleParameters parameters) => rule.GetStoppedBy((TParameters)parameters);

    public override void AddClaims(RuleParameters parameters, EntityId owner, ClaimList claims) =>
        rule.AddClaims((TParameters)parameters, owner, claims);

    public override bool DurationCountsWhileAsleep(RuleParameters parameters) =>
        rule.DurationCountsWhileAsleep((TParameters)parameters);

    public override StackId? GetStack(RuleParameters parameters) => rule.GetStack((TParameters)parameters);

    public override Refusal? Check(RuleParameters parameters, EntityId owner, WorldView world) =>
        rule.FindFault((TParameters)parameters) is { } fault ? new Refusal(fault) { IsMistake = true } : rule.Check((TParameters)parameters, owner, world);

    public override Refusal? CheckAhead(RuleParameters parameters, EntityId owner, WorldView world) =>
        rule.FindFault((TParameters)parameters) is { } fault ? new Refusal(fault) { IsMistake = true } : rule.CheckAhead((TParameters)parameters, owner, world);

    public override bool HasLostTarget(RuleParameters parameters, EntityId owner, WorldView world) => rule.HasLostTarget((TParameters)parameters, owner, world);

    public override StepOutline? Preview(EntityId use, RuleParameters parameters, EntityId owner, WorldView world) =>
        (rule as IPreviewStep<TParameters>)?.Preview(use, (TParameters)parameters, owner, world);

    public override string? FindFault(RuleParameters parameters) => rule.FindFault((TParameters)parameters);

    public override Assembly Code => rule.GetType().Assembly;

    public override double? GetStrength(RuleParameters parameters, EntityStore store, EntityId use, object? state)
    {
        double? strength = AskStrength((TParameters)parameters, store, use, state);
        return strength is double.NaN
            ? throw new InvalidOperationException($"The strength of the rule '{Name}' is not a number.")
            : strength;
    }

    public override StackAnswer Meet(PresentRule present, RuleParameters arriving, EntityId source, EntityId asker) =>
        rule.Meet(present, new ArrivingRule<TParameters>((TParameters)arriving, GetDuration(arriving), source) { AttachedBy = asker });

    public override bool LeavesRoomFor(RuleParameters parameters, EntityId use, RuleParameters other, EntityId giver, WorldView world) =>
        rule.LeavesRoomFor((TParameters)parameters, use, other, giver, world);

    protected virtual double? AskStrength(TParameters parameters, EntityStore store, EntityId use, object? state) =>
        rule.GetStrength(parameters);

    public override void WriteParameters(Utf8JsonWriter writer, RuleParameters parameters) =>
        reader().Write(writer, (TParameters)parameters);

    public override RuleParameters ReadParameters(JsonElement saved, int version)
    {
        return version == Version ? reader().Read<TParameters>(saved, SavePath)
            : throw new JsonException($"The rule '{Name}' was saved in version {version}, which version {Version} cannot read.");
    }

    public override string? FindOnlyInPlay(ContentReader content) =>
        content.FindOnlyInPlay(typeof(TParameters)) is { } member
            ? $"{member} is somebody of this world, which means nobody or somebody else in another. Keep their name."
            : null;

    public override bool CanLast => Overrides(nameof(IsLasting), typeof(TParameters));

    protected bool Overrides(string method, params Type[] parameters) =>
        rule.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, parameters)!.DeclaringType is not { IsGenericType: true } declaring
            || (declaring.GetGenericTypeDefinition() != typeof(Rule<>) && declaring.GetGenericTypeDefinition() != typeof(Rule<,>));

    public override void Resolve(ContentCatalog content, RuleParameters parameters, List<ContentProblem> problems) =>
        content.Resolve((TParameters)parameters, SavePath, problems);

    public override RuleParameters ReadRecorded(JsonElement saved, int version, ContentCatalog content, List<ContentProblem> problems)
    {
        RuleParameters parameters = ReadParameters(saved, version);
        if (content.ResolveSaved((TParameters)parameters, SavePath, problems) && problems.Count == 0)
        {
            parameters = ReadParameters(WriteParameters(parameters), Version);
            content.ResolveSaved((TParameters)parameters, SavePath, problems);
        }
        return parameters;
    }

    public override bool HasReference(RuleParameters parameters) => reader().HasReference((TParameters)parameters);
}
