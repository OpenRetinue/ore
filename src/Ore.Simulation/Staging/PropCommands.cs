// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Simulation.Commands;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Staging;

/// <summary>The command <c>bring</c>, which has a prop of a scene fly to a place and stay there, and <c>drop</c> for a prop.</summary>
internal sealed class PropCommands(StagedProps props)
{
    private const string Who = "who";
    private const string To = "to";
    private const string Seconds = "seconds";
    private const string Height = "height";
    private const string Scale = "scale";
    private const string Outcome = "outcome";
    private const string Harm = "harm";
    private const string Source = "source";
    private const string TurnRate = "turnRate";

    private static readonly Refusal IsNowhere = new("the prop is nowhere yet") { Kind = new("abilities:prop-nowhere") };

    private readonly StagedProps _props = props;

    public void AddTo(GameCommands commands)
    {
        commands.Add(
            "bring",
            [
                CommandParameter.Prop(Who),
                CommandParameter.PlaceOnBody(To).AsOptional(),
                CommandParameter.Number(Seconds, least: 0).AsOptional(),
                CommandParameter.Number(Height, least: 0).AsOptional(),
                CommandParameter.Number(Scale, least: 0).AsOptional(),
                CommandParameter.OneOf<StagedOutcome>(Outcome).AsOptional(),
                CommandParameter.Formula(Harm, least: 0).AsOptional(),
                CommandParameter.Somebody(Source).AsOptional(),
            ],
            Bring,
            findFault: FindFault);
        commands.KeepForScenes("bring");
        commands.AddEffectTime("bring", static read => read.GetValueOrDefault(Seconds) is float seconds and > 0 ? seconds : null, static call => SecondsOf(call));
        commands.AddForProps("drop", [CommandParameter.Prop(Who), CommandParameter.Formula("speed", least: 0).AsOptional(), CommandParameter.Number(TurnRate).AsOptional()], static call => StagedProps.IsProp(call.World, call[Who]), Drop);
    }

    private static string? FindFault(IReadOnlyDictionary<string, object> read)
    {
        bool isBlow = read.GetValueOrDefault(Outcome) is StagedOutcome and not StagedOutcome.Stays;
        return read.GetValueOrDefault(Outcome) is StagedOutcome.Returned ? $"a prop has no '{Outcome}' 'returned': bring it back"
            : !read.ContainsKey(To) && !read.ContainsKey(Scale) ? $"it needs '{To}' or '{Scale}'"
            : !read.ContainsKey(To) && (read.ContainsKey(Height) || read.ContainsKey(Outcome)) ? $"'{Height}' and '{Outcome}' go with '{To}'"
            : isBlow && read[To] is not WrittenPlace { Form: PlaceForms.Name or PlaceForms.Bone } ? $"with this '{Outcome}', '{To}' is somebody or their bone"
            : isBlow && read.GetValueOrDefault(Seconds) is not > 0f ? $"with this '{Outcome}', it needs '{Seconds}' above 0"
            : read.ContainsKey(Harm) && read.GetValueOrDefault(Outcome) is not StagedOutcome.Hit ? $"only the '{Outcome}' 'hit' has '{Harm}'"
            : read.ContainsKey(Source) && !isBlow ? $"'{Source}' goes with an '{Outcome}' other than 'stays'"
            : null;
    }

    private void Bring(RuleContext rule, CommandCall call, ICommandGiver giver)
    {
        WorldView world = rule.World;
        EntityId prop = call[Who];
        float seconds = SecondsOf(call);
        // Given a step or two early for that.
        seconds = seconds > 0 && call.SecondsToEffect is > 0 and var there ? there : seconds;
        if (call.Has(Scale))
        {
            Request<AttachOutcome> scaled = Replace(rule, StagedProps.FindScaleOf(world, prop), prop, new StagedPropScale(prop, StagedProps.GetScale(world, prop), call.GetNumber(Scale), seconds));
            if (!call.Has(To))
            {
                giver.Follow(scaled);
                return;
            }
        }
        PlaceOnBody to = call.GetPlaceOnBody(To);
        PlaceOnBody? from = _props.FindPlace(world, prop);
        if (from is null && seconds > 0)
        {
            giver.ReportOne(rule, new Refusal($"{IsNowhere.Reason}, so it does not fly, and is there at once") { Kind = IsNowhere.Kind });
        }
        float height = call.Has(Height) ? call.GetNumber(Height) : 0;
        StagedOutcome outcome = call.Has(Outcome) ? call.GetOneOf<StagedOutcome>(Outcome) : StagedOutcome.Stays;
        bool goesBack = outcome == StagedOutcome.Stays && to is { IsOnOne: true, First: { Bone: null, Offset: null } } && world.FindParameters<StandsFor>(prop) is { } stands && stands.Wearer == to.First.Of;
        to = goesBack ? StagedProps.PlaceOf(world.FindParameters<StandsFor>(prop)!) : to;
        StagedProp way = new(prop) { From = from, To = to, Turn = _props.FindTurn(world, prop), GoesBack = goesBack, Seconds = seconds, Gravity = seconds > 0 ? 8 * height / (seconds * seconds) : 0 };
        if (outcome != StagedOutcome.Stays)
        {
            way = way with
            {
                Blow = new(null, to.First.Of, outcome)
                {
                    PassesBy = outcome == StagedOutcome.Missed ? StagedBlow.UsualBy : null,
                    Harm = call.Has(Harm) ? call.GetNumber(Harm) : null,
                },
                Source = call.Has(Source) ? call[Source] : from is { IsOnOne: true } held ? held.First.Of : default,
            };
        }
        giver.Follow(Replace(rule, StagedProps.FindWayOf(world, prop), prop, way));
    }

    private void Drop(RuleContext rule, CommandCall call, ICommandGiver giver)
    {
        EntityId prop = call[Who];
        if (_props.FindPlace(rule.World, prop) is not { } from)
        {
            giver.ReportOne(rule, IsNowhere);
            return;
        }
        StagedProp way = new(prop)
        {
            From = from,
            Speed = call.Has("speed") ? call.GetNumber("speed") : 0,
            TurnRate = call.Has(TurnRate) ? call.GetNumber(TurnRate) : StagedProp.UsualTurnRate,
            Turn = _props.FindTurn(rule.World, prop),
        };
        giver.Follow(Replace(rule, StagedProps.FindWayOf(rule.World, prop), prop, way));
    }

    /// <summary>Has a prop take a new way in place of the one before.</summary>
    internal static Request<AttachOutcome> Replace(RuleContext rule, EntityId before, EntityId prop, RuleParameters way)
    {
        if (before != default)
        {
            rule.End(before);
        }
        return rule.Attach(new Attach(rule.World.Entity, way) { Lasts = Lasts.ByItself, BoundTo = [prop] }, out _);
    }

    private static float SecondsOf(CommandCall call) => call.Has(Seconds) ? call.GetNumber(Seconds) : 0;
}
