// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation;
using Ore.Simulation.Commands;
using Ore.Simulation.Facts;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Dialogue;

/// <content>Running the text, with its commands.</content>
internal sealed partial class ConversationRule
{
    // The answer of a command is awaited with a delegate of its own, and a command is rare in a talk.
    [IgnoreAllocation]
    void ICommandGiver.Follow<TOutcome>(Request<TOutcome> request) =>
        request.Then((rule, _) => Continue(rule, ScriptPlace.WentOn)).IfRefused(static (rule, why) => FailCommand(rule, why));

    [IgnoreAllocation]
    void ICommandGiver.FollowOne<TOutcome>(Request<TOutcome> request, string name, bool isLast)
    {
        ICommandGiver giver = this;
        request = request.IfRefused((rule, why) =>
        {
            giver.ReportOne(rule, ICommandGiver.NameIn(why, name));
            if (isLast)
            {
                Continue(rule, ScriptPlace.WentOn);
            }
        });
        if (isLast)
        {
            request.Then((rule, _) => Continue(rule, ScriptPlace.WentOn));
        }
    }

    void ICommandGiver.FollowRule(RuleContext rule, in Attach attach)
    {
        rule.Attach(attach with { Lasts = Lasts.WithRule }, out EntityId use).IfRefused(static (rule, why) => FailCommand(rule, why));
        SetState(rule, State(rule) with { Command = new WeakId(use) });
        if (float.IsFinite(_options.ReportsWaitAfter))
        {
            rule.StartTimer(ConversationTimer.Report, _options.ReportsWaitAfter);
        }
    }

    // Made when the node of a talk is gone from the text.
    [IgnoreAllocation]
    private static void NoText(RuleContext rule, ConversationState state)
    {
        rule.Fail(new Refusal($"there is no text '{state.Node}'") { IsMistake = true });
        rule.ReportError($"There is no text '{state.Node}'.");
    }

    private void Begin(RuleContext rule)
    {
        SetState(rule, State(rule) with { Step = ConversationStep.Talks });
        Run(rule, State(rule).Place);
    }

    private void Continue(RuleContext rule, string answer) => Run(rule, State(rule).Place.With(answer));

    // The script is Yarn, which makes a machine for each step and the lines that it reads, and the step gives its pause as new objects.
    [IgnoreAllocation]
    private void Run(RuleContext rule, ScriptPlace place)
    {
        rule.StopTimer(ConversationTimer.LineOver);
        rule.StopTimer(ConversationTimer.Report);
        FactScope scope = ScopeOf(rule);
        WorldView view = rule.World;
        RuleScriptWorld world = new(_names, scope, rule.Random, name => _conversations.GetCount(view, name), _content.Find);
        ScriptStep step;
        try
        {
            step = _options.Script.Run(place, world);
        }
        catch (ScriptChangedException)
        {
            rule.Fail(Conversations.TextChanged);
            return;
        }
        catch (Exception error)
        {
            FailCommand(rule, new Refusal(error.Message) { IsMistake = true });
            return;
        }
        PauseKind kind = step.Pause switch
        {
            LinePause => PauseKind.Line,
            ChoicePause => PauseKind.Choice,
            _ => PauseKind.Command,
        };
        SetState(rule, State(rule).At(step.Place) with
        {
            Pause = State(rule).Pause + 1,
            Kind = kind,
            Command = null,
        });
        if (world.Counts.Count > 0)
        {
            rule.Request(_count, new Counted(view.Entity, world.Counts));
        }
        bool isStarted = false;
        for (int index = 0; index < world.Facts.Count; index++)
        {
            Request<FactSet> set = rule.SetFact(world.Facts[index] with { Source = rule.Owner }).IfRefused(FailCommand);
            // The command may read what was set, and a talk whose last fact is refused has not finished, so both wait for the answer to the last one.
            if (index == world.Facts.Count - 1 && step.Pause is CommandPause or EndPause)
            {
                isStarted = true;
                set.Then((Talk: this, step.Pause, Scope: scope), static (rule, _, next) =>
                {
                    if (!rule.World.Exists(rule.Id))
                    {
                        return;
                    }
                    if (next.Pause is CommandPause command)
                    {
                        next.Talk.Start(rule, command, next.Scope);
                    }
                    else
                    {
                        rule.End();
                    }
                });
            }
        }
        switch (step.Pause)
        {
            case EndPause:
                if (!isStarted)
                {
                    rule.End();
                }
                return;
            case CommandPause command when !isStarted:
                Start(rule, command, scope);
                break;
            case LinePause when _options.Script.Find(State(rule).Start)?.SecondsPerLine is { } seconds:
                rule.StartTimer(ConversationTimer.LineOver, seconds);
                break;
        }
        rule.Request(_tell, new PauseChanged(rule.Id, rule.Owner));
    }

    private void Start(RuleContext rule, CommandPause command, FactScope scope)
    {
        if (!_commands.TryRead(command.Name, command.Arguments, out PreparedCommand? prepared, out string? problem))
        {
            FailCommand(rule, Mistake(problem));
            return;
        }
        try
        {
            prepared.Start(rule, scope, this);
        }
        catch (Exception error)
        {
            FailCommand(rule, Mistake(error.Message));
        }
    }

    // Made when a command of a talk fails.
    [IgnoreAllocation]
    private static Refusal Mistake(string reason) => new(reason) { IsMistake = true };

    // Whoever wrote the text sees only a window that closes, so it is reported. Made when a command of a talk is refused.
    [IgnoreAllocation]
    private static void FailCommand(RuleContext rule, Refusal why)
    {
        rule.Fail(why);
        rule.ReportError($"The talk at '{State(rule).Node}' has ended, since something in it was refused: {why.Reason}.");
    }

    // A command of the talk may keep the scope for its callbacks, so it is not given back to the pool. Made for each step of a talk, which makes a Yarn machine anyway.
    [IgnoreAllocation]
    private FactScope ScopeOf(RuleContext rule) =>
        new(_names, rule.World, [.. Conversations.CastOf(rule.World, State(rule)).Select(one => (one.Role, one.Who))]);
}
