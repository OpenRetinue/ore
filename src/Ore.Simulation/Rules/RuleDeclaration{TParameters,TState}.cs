// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;
using Ore.Content;
using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <inheritdoc/>
internal sealed class RuleDeclaration<TParameters, TState>(
    string name,
    int version,
    Rule<TParameters, TState> rule,
    StateKind<TState> state,
    Func<ContentReader> reader)
    : RuleDeclaration<TParameters>(name, version, rule, state, reader)
    where TParameters : RuleParameters
    where TState : struct
{
    private StateKind<TState> Kind => (StateKind<TState>)State!;

    public override void AddState(EntityStore store, EntityId use) => store.Set(use, Kind, default);

    public override bool FitsState(object state) => state is TState;

    public override void SetState(EntityStore store, EntityId use, object state) => store.Set(use, Kind, (TState)state);

    public override Func<JsonElement>? TakeLastingState(WorldView world, EntityStore store, EntityId use) =>
        FindLasting(world, store, use) is { } lasting ? Kind.Form.WriteLater(lasting) : null;

    public override bool IsStateAsNew(WorldView world, EntityStore store, EntityId use) =>
        FindLasting(world, store, use) is not { } lasting || EqualityComparer<TState>.Default.Equals(lasting, default);

    public override string? FindOnlyInPlay(ContentReader content) => base.FindOnlyInPlay(content)
        ?? (!Overrides(nameof(Rule<,>.GetLasting), typeof(WorldView), typeof(EntityId), typeof(TState).MakeByRefType())
            && SavedFormCheck.FindWeakId(typeof(TState), typeof(TState).Name) is { } member
                ? $"{member} is a {nameof(WeakId)}, which means nobody or somebody else in another world. Keep their name, or leave them out in {nameof(Rule<,>.GetLasting)}."
                : null);

    private TState? FindLasting(WorldView world, EntityStore store, EntityId use) =>
        store.TryGet(use, Kind, out TState state) ? ((Rule<TParameters, TState>)Rule).GetLasting(world, use, state) : null;

    protected override double? AskStrength(TParameters parameters, EntityStore store, EntityId use, object? state)
    {
        TState present = state is TState given ? given : store.TryGet(use, Kind, out TState stored) ? stored : default;
        return ((Rule<TParameters, TState>)Rule).GetStrength(parameters, present);
    }
}
