// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Navigation;
using Ore.Physics.Shapes;
using Ore.Simulation.Facts;
using Ore.Simulation.Items;
using Ore.Simulation.Projectiles;
using Ore.Simulation.State;
using Ore.Simulation.Volumes;

namespace Ore.Simulation.Rules;

/// <summary>An entity to create, complete with its rules, so that it never exists half made.</summary>
public sealed record NewEntity
{
    /// <summary>The name by which content speaks of it, or null for none. No two entities have the same one at once, so a second one is
    /// refused. It is free again when its entity is removed. <see cref="GiveName"/> gives one later.</summary>
    public DefinitionId? Name { get; init; }

    /// <summary>The state it has from the start, and its links.</summary>
    public IReadOnlyList<StateValue> States { get; init; } = [];

    /// <summary>The facts of an actor that do not begin with their default.</summary>
    public IReadOnlyList<NewFact> Facts { get; init; } = [];

    /// <summary>The space it takes up where it stands. It keeps this body for as long as it exists.</summary>
    public CylinderShape? Body { get; init; }

    /// <summary>The space in which projectiles and areas reach it, or null for its <see cref="Body"/>. It stands on the same ground, and is at least half as high, so that the
    /// middle of the body, at which all aim, is in it. With an <see cref="Hitbox.Offset"/> it stands apart, as does each box, and all aim at its own middle.</summary>
    public Hitbox? Hitbox
    {
        get => _hitbox?.Value;
        init => _hitbox = Box(value);
    }

    /// <summary>The radius of a ball around the middle of the body, or of a hitbox that stands apart, in metres. An area reaches it as soon as it touches this ball. Null for the <see cref="Hitbox"/> or the
    /// <see cref="Body"/>. Projectiles do not count it.</summary>
    public float? BoundingRadius { get; init; }

    /// <summary>Where its body stands, or null for nowhere yet. <see cref="Movement.PutBodies"/> can give it a place later.</summary>
    public NavigationPlace? Place { get; init; }

    /// <summary>How its body faces there, as in <see cref="Movement.Turning"/>.</summary>
    public float Facing { get; init; }

    /// <summary>The volume that it is, for an entity without a body.</summary>
    public Volume? Volume
    {
        get => _volume?.Value;
        init => _volume = Box(value);
    }

    /// <summary>The projectile that it is, for an entity without a body.</summary>
    public Projectile? Projectile
    {
        get => _projectile?.Value;
        init => _projectile = Box(value);
    }

    /// <summary>For a projectile: another one out of which it comes, or null. It passes over all whom that one has struck when this is asked for, and over nobody
    /// if that one is gone by then.</summary>
    public EntityId? SplitFrom
    {
        get => _splitFrom?.Value;
        init => _splitFrom = Box(value);
    }

    /// <summary>For a projectile: somebody whom it passes over, such as whoever it begins at, or null. They may be gone.</summary>
    public EntityId? PassesOver
    {
        get => _passesOver?.Value;
        init => _passesOver = Box(value);
    }

    /// <summary>Where it is, for an item, which has no body.</summary>
    public NewItem? Item
    {
        get => _item?.Value;
        init => _item = Box(value);
    }

    // Apart, since most of what is created has none of them, and each copy of this would have the size of all.
    private sealed record Boxed<T>(T Value)
        where T : struct;

    private readonly Boxed<Hitbox>? _hitbox;
    private readonly Boxed<Volume>? _volume;
    private readonly Boxed<Projectile>? _projectile;
    private readonly Boxed<EntityId>? _splitFrom;
    private readonly Boxed<EntityId>? _passesOver;
    private readonly Boxed<NewItem>? _item;

    private static Boxed<T>? Box<T>(T? value)
        where T : struct => value is { } one ? new(one) : null;

    /// <summary>Whether it is a group, which is an entity without a body. Its members have the rule <see cref="Groups.Member"/>. It is
    /// removed when the last one leaves, but not before somebody has joined it, and it is away while all of them are.</summary>
    /// <remarks>A rule of a group is asked and told about whatever happens to a member, wherever that one is, with
    /// <see cref="Role.IsMember"/> and <see cref="AsMember"/>. It does not hear what members do to others.</remarks>
    public bool IsGroup { get; init; }

    /// <summary>The rules to attach, in this order.</summary>
    public IReadOnlyList<RuleParameters> Rules { get; init; } = [];

    /// <summary>What lasted of a former entity, or null for one that is new. It is laid over all of this: its states replace those of the same kind, and its
    /// rules go on where they were, without being told <see cref="Attached"/> again.</summary>
    public EntityRecord? Record { get; init; }

    /// <summary>How long ago <see cref="Record"/> was taken. The times of its rules that count on while a rule sleeps have run on for as long, and the others
    /// stood still. Leave it out in another world, where that time does not count.</summary>
    public double SecondsSinceRecord { get; init; }

    /// <summary>Rules that follow after these, each with the skill without which it sleeps.</summary>
    internal IReadOnlyList<(DefinitionId Giver, RuleParameters Rule)> Given { get; init; } = [];
}
