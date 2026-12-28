// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;
using Ore.Content;
using Ore.Narrative.Scenes;
using Ore.Navigation;
using Ore.Simulation;
using Ore.Simulation.Abilities;
using Ore.Simulation.Actors;
using Ore.Simulation.Combat;
using Ore.Simulation.Projectiles;
using Ore.Simulation.Ragdolls;
using Ore.Simulation.Rules;
using Ore.Simulation.Staging;
using Ore.Simulation.State;
using Ore.Simulation.Things;

namespace Ore.Presentation.Scenes;

/// <summary>Writes what happens in a world while a scene plays, one line of JSON for each event, such as for sounds that are laid under a film later.</summary>
/// <remarks>The second of the scene and that of the film are asked for apart, since slow motion makes a film longer than its scene.</remarks>
public sealed class SceneEventLog : IDisposable
{
    private readonly TextWriter _writer;
    private readonly Func<double?> _sceneSecond;
    private readonly Func<double?> _filmSecond;
    private readonly Func<EntityId, string?> _nameOf;
    private readonly List<IDisposable> _listening = [];
    private readonly List<SceneAudio> _audio = [];
    private World? _world;

    /// <param name="writer">Gets the lines. It stays open.</param>
    /// <param name="sceneSecond">The second of the scene now, or null while nothing is written.</param>
    /// <param name="filmSecond">The second of the film now, or null without a film.</param>
    /// <param name="nameOf">What somebody is called, such as their role, or null if it does not know. Then it is the name in the level, or none.</param>
    public SceneEventLog(TextWriter writer, Func<double?> sceneSecond, Func<double?> filmSecond, Func<EntityId, string?> nameOf)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(sceneSecond);
        ArgumentNullException.ThrowIfNull(filmSecond);
        ArgumentNullException.ThrowIfNull(nameOf);
        (_writer, _sceneSecond, _filmSecond, _nameOf) = (writer, sceneSecond, filmSecond, nameOf);
    }

    /// <summary>The scenes of the game, whose sounds with a name are written when they begin. Without them they are left out.</summary>
    public ScenesView? Scenes { get; init; }

    /// <summary>How many lines it has written.</summary>
    public int Count { get; private set; }

    /// <summary>Listens to a world, in place of the one before.</summary>
    public void Attach(World world)
    {
        ArgumentNullException.ThrowIfNull(world);
        Dispose();
        _world = world;
        Listen<AbilityStarted>(happened => Write("cast", happened.Event.User, with: happened.Event.Ability.Value));
        Listen<Struck>(happened => Write("hit", happened.Event.Outcome));
        Listen<Harmed>(happened => Write("harm", happened.Event.Outcome));
        Listen<BlowAvoided>(happened => Write("miss", happened.Event.Outcome));
        Listen<StagedShotLeft>(happened => Write("shot", happened.Event.User, at: happened.Event.Point));
        Listen<StagedEnd>(happened => Write(
            happened.Event.Outcome switch { StagedOutcome.Hit => "hit", StagedOutcome.Missed => "miss", StagedOutcome.Returned => "returned", _ => "blocked" },
            happened.Target, by: happened.Event.User, with: happened.Event.Kind == default ? null : happened.Event.Kind.Value));
        // The shot, its shooter and whom it is aimed at are told too.
        Listen<ProjectileDeflected>(happened =>
        {
            if (happened.Target == happened.Event.By)
            {
                Write("deflected", happened.Event.By, by: happened.Event.Shooter, at: happened.Event.Point);
            }
        });
        Listen<ProjectileBounced>(happened =>
        {
            if (happened.Target == happened.Event.Projectile)
            {
                Write("bounced", happened.Event.Projectile, at: happened.Event.Point);
            }
        });
        Listen<PropBounced>(happened => Write("bounced", happened.Event.Prop, at: happened.Event.Point));
        Listen<PropSettled>(happened => Write("rest", happened.Event.Prop, at: happened.Event.Point));
        Listen<RagdollBegan>(happened => Write("fall", happened.Event.Body));
        Listen<WentDown>(happened => Write("fall", happened.Target, by: happened.Event.Source));
        Listen<Died>(happened => Write("death", happened.Event.Who, by: happened.Event.Source));
        Listen<SoundPlayed>(happened => Write("sound", happened.Event.At == world.Entity ? default : happened.Event.At, with: happened.Event.Sound, at: happened.Event.Point));
    }

    /// <summary>Writes the shots that began in the last step, which no event tells. Call it after each step.</summary>
    public void Follow(World world)
    {
        ArgumentNullException.ThrowIfNull(world);
        foreach (ProjectileChange change in world.ProjectileChanges)
        {
            if (change.Causes.HasFlag(ProjectileChangeCauses.New))
            {
                EntityId shooter = world.View.TryGetProjectile(change.Projectile, out Projectile shot) ? shot.Shooter : default;
                Write("shot", shooter, at: change.PositionBefore);
            }
        }
        Scenes?.FindAudio(world.View, _audio);
        foreach (SceneAudio audio in _audio)
        {
            if (audio.Began == world.Tick && audio.Audio.Sound is { } sound)
            {
                Write("sound", audio.At.Of, with: sound, at: audio.At.Point);
            }
        }
    }

    /// <summary>Writes an event that the host or the game knows of, such as a step of a foot.</summary>
    /// <param name="what">What happens.</param>
    /// <param name="who">To whom, or who does it, or the default for nobody.</param>
    /// <param name="by">Who did it to them, or the default.</param>
    /// <param name="with">With what, or null.</param>
    /// <param name="at">Where, or null for where they are.</param>
    public void Write(string what, EntityId who, EntityId by = default, string? with = null, Vector3? at = null)
    {
        if (_sceneSecond() is not { } second)
        {
            return;
        }
        Vector3? place = at ?? (who != default && _world is { } world && world.Exists(who) && world.View.TryGetPlace(who, out NavigationPlace found) ? found.Position : null);
        SceneEventLine line = new()
        {
            Second = Math.Round(second, 3),
            Film = _filmSecond() is { } film ? Math.Round(film, 3) : null,
            What = what,
            Who = NameOf(who),
            By = NameOf(by),
            With = with,
            At = place is { } point ? [Round(point.X), Round(point.Y), Round(point.Z)] : null,
        };
        _writer.WriteLine(JsonSerializer.Serialize(line, SceneEventForms.Default.SceneEventLine));
        Count++;
    }

    /// <summary>Stops listening. The writer stays open.</summary>
    public void Dispose()
    {
        foreach (IDisposable listening in _listening)
        {
            listening.Dispose();
        }
        _listening.Clear();
        _world = null;
    }

    private static double Round(float meters) => Math.Round(meters, 2);

    private void Listen<TEvent>(Action<WorldEvent<TEvent>> handler)
        where TEvent : struct => _listening.Add(_world!.Events.Listen(handler));

    private void Write(string what, in HarmOutcome outcome)
    {
        DefinitionId kind = default;
        double most = double.NegativeInfinity;
        foreach (HarmPart part in outcome.Parts)
        {
            if (part.Left > most)
            {
                (kind, most) = (part.Kind, part.Left);
            }
        }
        Write(what, outcome.Context.Target, outcome.Context.Source, kind == default ? null : kind.Value);
    }

    private string? NameOf(EntityId who) =>
        who == default ? null : _nameOf(who) ?? (_world is { } world && world.Exists(who) && world.View.TryGetName(who, out DefinitionId name) ? name.Value : null);
}

internal sealed record SceneEventLine
{
    public required double Second { get; init; }

    public double? Film { get; init; }

    public required string What { get; init; }

    public string? Who { get; init; }

    public string? By { get; init; }

    public string? With { get; init; }

    public double[]? At { get; init; }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(SceneEventLine))]
internal sealed partial class SceneEventForms : JsonSerializerContext;
