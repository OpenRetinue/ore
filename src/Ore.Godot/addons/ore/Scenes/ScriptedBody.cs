// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

#nullable enable

using System;
using System.Text.Json;
using Godot;
using Ore.Presentation.Scenes;
using Ore.Simulation;
using Ore.Simulation.Orders;
using Ore.Simulation.State;

namespace Ore.Godot;

/// <summary>What a script of the game can ask about its scene and the person on whom it is, alike in C# and in GDScript. It tells of the picture that is made now.</summary>
/// <param name="script">The script.</param>
public sealed partial class ScriptedBody(RunningScript script) : RefCounted
{
    /// <summary>On whom it is, for a script in C#.</summary>
    public EntityId Who => script.Who;

    /// <inheritdoc cref="RunningScript.Seconds" />
    public float Seconds => script.Seconds;

    /// <summary>What the scene has told it so far, the oldest first, and at most the last 16. After a load it has those from before too.</summary>
    public global::Godot.Collections.Array<ScriptedStep> Steps { get; } = [];

    /// <summary>How fast the person walks and where to, in metres a second in the world. It is zero for who stands or is moved by something else.</summary>
    public Vector3 Velocity { get; private set; }

    /// <summary>Whether something throws the person, such as a push or a fall.</summary>
    public bool IsPushed { get; private set; }

    /// <summary>The clip that content has the person play, or an empty text.</summary>
    public string Clip { get; private set; } = "";

    /// <summary>How far that clip is.</summary>
    public float ClipSeconds { get; private set; }

    /// <summary>Finds a place of the last step that names it: a <see cref="Vector3"/> in the world as it is drawn, or null if no step does or it is gone.</summary>
    public Variant FindPlace(string name) => script.FindPlace(name) is { } place ? place.ToGodot() : default(Variant);

    internal void Follow(WorldView world, float fraction)
    {
        for (int index = 0; index < script.Steps.Count; index++)
        {
            RunningScriptStep step = script.Steps[index];
            if (Steps.Count == 0 || step.Number > Steps[^1].Number)
            {
                Steps.Add(new ScriptedStep(step));
            }
        }
        while (Steps.Count > script.Steps.Count)
        {
            Steps.RemoveAt(0);
        }
        bool isThere = world.Exists(script.Who);
        Velocity = isThere ? world.GetVelocity(script.Who).ToGodot() : Vector3.Zero;
        IsPushed = isThere && world.GetShareOfFlight(script.Who) is not null && !(world.TryGetJumpProgress(script.Who, out JumpProgress jump) && jump.Stage == JumpStage.InTheAir);
        bool plays = world.TryGetClip(script.Who, out CurrentClip clip);
        Clip = plays ? clip.Name : "";
        ClipSeconds = plays ? clip.Elapsed + (clip.IsOver ? 0 : fraction * clip.Rate / world.TicksPerSecond) : 0;
    }
}

/// <summary>A step of a scene that has told a script something.</summary>
public sealed partial class ScriptedStep : RefCounted
{
    private readonly RunningScriptStep _step;

    internal ScriptedStep(RunningScriptStep step)
    {
        _step = step;
        // Godot reads every number as a float, as from any other JSON.
        Parameters = Json.ParseString(JsonSerializer.Serialize(step.Parameters)).AsGodotDictionary();
    }

    /// <summary>Counts the steps that the script was told, from 0. A script that keeps the last one it has seen finds what is new.</summary>
    public int Number => _step.Number;

    /// <summary>How long ago it began, in the time of <see cref="ScriptedBody.Seconds"/>.</summary>
    public float SecondsAgo => _step.SecondsAgo;

    /// <summary>How long the weight takes to get to <see cref="Weight"/>.</summary>
    public float Seconds => _step.Seconds;

    /// <summary>The weight at the end of it.</summary>
    public float Weight => _step.Weight;

    /// <summary>The <c>parameters</c> of the step.</summary>
    public global::Godot.Collections.Dictionary Parameters { get; }
}
