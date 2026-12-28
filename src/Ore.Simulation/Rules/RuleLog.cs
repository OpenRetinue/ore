// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Microsoft.Extensions.Logging;
using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <summary>What the rules write to the log.</summary>
internal static partial class RuleLog
{
    [LoggerMessage(Level = LogLevel.Error, Message = "The rule '{Rule}' ({Use}, {Parameters}) failed. What it asked for in this call was dropped, or its answer left out.")]
    public static partial void Failed(ILogger logger, string rule, EntityId use, RuleParameters? parameters, Exception error);

    [LoggerMessage(Level = LogLevel.Error, Message = "The operation '{Operation}', asked for by {Asker}, failed before it changed anything.")]
    public static partial void OperationFailed(ILogger logger, string operation, string asker, Exception error);

    [LoggerMessage(Message = "{Request}, asked for by {Asker}, was refused: {Reason}")]
    public static partial void Refused(ILogger logger, LogLevel level, string request, string asker, string reason);

    [LoggerMessage(Level = LogLevel.Debug, Message = "The rule {Rule} ({Use}) starts {What}, and then ends or sleeps.")]
    public static partial void StartedTooLate(ILogger logger, string rule, EntityId use, string what);

    [LoggerMessage(Level = LogLevel.Debug, Message = "The rule {Rule} ({Use}) falls asleep while it waits for a timer.")]
    public static partial void SetAside(ILogger logger, string rule, EntityId use);

    [LoggerMessage(Level = LogLevel.Error, Message = "In tick {Tick}, {Asker}: {What}")]
    public static partial void Reported(ILogger logger, long tick, string asker, string what, Exception error);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Some kinds have a skeleton, and this world has no WorldPhysics.Ragdolls, so the dead lie where they die, and nobody hangs limp.")]
    public static partial void NoRagdolls(ILogger logger);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The poses of '{Skeleton}' have no clip '{Clip}', so whoever dies in it falls as if standing.")]
    public static partial void NoPoses(ILogger logger, string skeleton, string clip);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The hitboxes '{Hitboxes}' do not list the clip '{Clip}'. Whoever plays it can get the box of another clip or of their kind, so list all clips of the model.")]
    public static partial void NoClip(ILogger logger, string hitboxes, string clip);

    [LoggerMessage(Level = LogLevel.Warning, Message = "In tick {Tick}, {Asker}: {What}")]
    public static partial void Warned(ILogger logger, long tick, string asker, string what);

    [LoggerMessage(Level = LogLevel.Information, Message = "In tick {Tick}, {Asker}: {What}")]
    public static partial void Informed(ILogger logger, long tick, string asker, string what);
}
