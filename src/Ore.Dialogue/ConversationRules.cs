// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation;
using Ore.Simulation.Commands;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.Triggers;

namespace Ore.Dialogue;

/// <summary>The setup call of talks for a game.</summary>
public static class ConversationRules
{
    /// <summary>Lets actors talk, with the rule <see cref="Conversation"/>. Texts read the facts of the game, and can give its commands: the
    /// talk goes on when a command is done, and ends as failed if it is refused. The command <c>talk {speaker} {listener} {text}</c> begins one.
    /// </summary>
    /// <exception cref="ArgumentException">It is added already, a role is there twice, or a number is not above 0.</exception>
    public static Conversations AddConversations(this GameSetup setup, ConversationOptions options)
    {
        ArgumentNullException.ThrowIfNull(setup);
        ArgumentNullException.ThrowIfNull(options);
        if (!(options.Distance > 0 && options.MostSecondsToTurn > 0))
        {
            throw new ArgumentException("The distance and the time to turn have to be above 0.", nameof(options));
        }
        HashSet<string> roles = new(StringComparer.Ordinal);
        foreach (string role in (string[])[ConversationOptions.Speaker, ConversationOptions.Listener, .. options.Roles.Select(role => role.Name)])
        {
            if (!roles.Add(role))
            {
                throw new ArgumentException($"The role '{role}' is there twice.", nameof(options));
            }
            setup.Facts.AddRole(role);
        }
        RuleSchemaBuilder rules = setup.Rules;
        ConditionKind talks = rules.AddClaim("dialogue:talks", new ClaimOptions { IsExclusive = true });
        ConditionKind listens = rules.AddClaim("dialogue:listens", new ClaimOptions
        {
            HoldsTarget = true,
            MayPass = static (in Attach order, WorldView _) => Conversations.IsClipWithEnd(order.Parameters),
            MayPassIfNew = (in Attach order, WorldView world) => order.Parameters is Animate || Conversations.IsBesideTalk(world, order, talks),
        });
        CountOperation count = new(rules.States.AddList("dialogue:counts", 1, ConversationForms.Default.ScriptCount, isLasting: true));
        Conversations conversations = new(options, talks, listens, count.Counts);
        TellOperation<PauseChanged> tell = new(static changed => changed.Speaker);
        rules.AddOperation("dialogue:go-on", conversations.GoOnOperation);
        rules.AddOperation("dialogue:count", count);
        rules.AddOperation("dialogue:pause", tell);
        TellOperation<TalkEnded> tellEnded = new(static ended => ended.World);
        rules.AddOperation("dialogue:ended", tellEnded);
        rules.AddRule("dialogue:takes-part", 1, new TakesPartRule(talks, listens));
        rules.AddRule(
            "dialogue:conversation", 1, new ConversationRule(options, setup, conversations, count, tell, tellEnded), ConversationForms.Default.ConversationState);
        rules.AddSaveCheck(conversations.CheckSave);
        setup.Commands.Add(
            "talk",
            [
                CommandParameter.Actor(ConversationOptions.Speaker),
                CommandParameter.Somebody(ConversationOptions.Listener).AsPresent(),
                CommandParameter.Known("text", "a talk", node => options.Script.Find(node) is not null),
            ],
            static call => new Attach(
                call[ConversationOptions.Speaker], new Conversation(call[ConversationOptions.Listener]) { Node = call.GetText("text") }),
            waits: true,
            limit: float.PositiveInfinity);
        return conversations;
    }
}
