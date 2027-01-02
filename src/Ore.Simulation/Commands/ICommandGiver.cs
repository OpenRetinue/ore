// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Commands;

/// <summary>A rule that gives commands, and says what follows from the answer. A talk waits until a command is done.</summary>
public interface ICommandGiver
{
    /// <summary>A command has asked for something. Say here what to do when it has landed or was refused.</summary>
    void Follow<TOutcome>(Request<TOutcome> request)
        where TOutcome : struct;

    /// <summary>A command attaches a rule that takes time, such as a shop. Attach it, and say what to do when it has ended, or is done as
    /// <see cref="StartedRuleDone"/> says.</summary>
    void FollowRule(RuleContext rule, in Attach attach);

    /// <summary>A command attaches a rule that stays when the command is done, such as <see cref="Things.Hidden"/>. It stays until something ends it, also when its region is left,
    /// unless the giver takes back what it did, as a scene does at its end.</summary>
    void FollowLasting(RuleContext rule, in Attach attach)
    {
        Request<AttachOutcome> request = rule.Attach(MakeLasting(rule, attach), out EntityId lasting);
        HearOfLasting(rule, lasting);
        Follow(request);
    }

    /// <summary>Hears of a rule of <see cref="FollowLasting"/>, which has not landed yet and may be refused. This is for a giver that has to know later what it did.</summary>
    /// <param name="rule">The rule that gives the command.</param>
    /// <param name="lasting">The use of the rule that stays.</param>
    void HearOfLasting(RuleContext rule, EntityId lasting)
    {
    }

    /// <summary>Says for how long a rule of <see cref="FollowLasting"/> stays. A giver that takes back what it did binds it to itself here.</summary>
    Attach MakeLasting(RuleContext rule, in Attach attach) => attach with { IsLasting = true };

    /// <summary>A command has asked for something for one of several, see <see cref="CommandParameter.Several"/>. A refusal is reported and stops nobody else. With the
    /// last one the command is done, also if that one was refused.</summary>
    /// <param name="request">What it has asked for.</param>
    /// <param name="name">For whom, as content names them.</param>
    /// <param name="isLast">Whether nobody comes after them.</param>
    void FollowOne<TOutcome>(Request<TOutcome> request, string name, bool isLast)
        where TOutcome : struct => request.IfRefused((Giver: this, name), static (rule, why, one) => one.Giver.ReportOne(rule, NameIn(why, one.name)));

    /// <summary>Something was refused for one of several, or that one is not there, and the rest goes on. Their name is the <see cref="Refusal.Subject"/>.</summary>
    void ReportOne(RuleContext rule, Refusal why) => rule.Inform($"A command left somebody out: {why.Reason}.");

    /// <summary>The refusal with the name of whom it is about before the reason.</summary>
    protected static Refusal NameIn(Refusal why, string name) => new($"'{name}': {why.Reason}") { Kind = why.Kind, Subject = name, About = why.About, IsMistake = why.IsMistake };
}
