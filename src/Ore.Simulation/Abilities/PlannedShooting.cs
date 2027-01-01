// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Collections.Immutable;
using System.Globalization;
using System.Numerics;
using System.Runtime.InteropServices;
using Ore.Content;
using Ore.Content.Formulas;
using Ore.Navigation;
using Ore.Physics;
using Ore.Physics.Shapes;
using Ore.Simulation.Combat;
using Ore.Simulation.Definitions;
using Ore.Simulation.Facts;
using Ore.Simulation.Projectiles;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Abilities;

/// <summary>The shots of an effect: how many there are, where they begin and which way they fly.</summary>
/// <param name="abilities">The abilities.</param>
/// <param name="ability">The one that shoots.</param>
/// <param name="shoot">What it shoots.</param>
/// <param name="index">The place of the effect among those of its list, by which a shot keeps its numbers.</param>
internal sealed class PlannedShooting(Abilities abilities, AbilityDefinition ability, AbilityShooting shoot, int index)
{
    // In metres. A shot from a wall starts this far off it at least, where it does not touch it from behind.
    private const float Clearance = 2e-3f;

    private static readonly IReadOnlyList<string> Enemies = [AbilityPlan.Enemy];

    private readonly Abilities _abilities = abilities;
    private readonly AbilityDefinition _ability = ability;
    private readonly AbilityShooting _shoot = shoot;
    private readonly int _index = index;
    private readonly Formula[] _prefers = [.. shoot.Prefers?.Values ?? []];
    private readonly bool _prefersByUser = shoot.Prefers?.Values.Any(formula => abilities.RolesIn(formula).Contains(AbilityPlan.User)) == true;

    private readonly bool _draws = shoot.Prefers?.Values.Any(formula => abilities.RolesIn(formula).Contains(DrawnNumber.RoleName)) == true;

    private PartsOfDefinition? _parts;

    /// <summary>The place that it names on whomever it begins at, or null.</summary>
    public string? AttachmentPoint => _shoot.AttachmentPoint;

    public bool BeginsAtUser => _shoot.From == ShotOrigin.User && _shoot.Orbits is null;

    /// <summary>Whether they begin at a thing of a level or at a point.</summary>
    public bool BeginsAtPlace => _shoot.From.IsPlace;

    public DefinitionReference<EntityDefinition> What => _shoot.What;

    /// <summary>The formulas by which the best is aimed at.</summary>
    public IReadOnlyList<Formula> Prefers => _prefers;

    /// <summary>The radius of what flies.</summary>
    public float Radius => _shoot.What.Definition.Projectile!.Radius;

    public string? FindFault() =>
        _shoot.What.Definition.Projectile is null ? $"'{_shoot.What.Id}' has no 'projectile', so nobody can shoot it."
            : _shoot.AttachmentPoint is { } name && _abilities.FindFaultOfPoint(name) is { } unknown ? unknown
            : _shoot.Orbits is { } orbits ? FindFault(orbits)
            : _shoot.Limit is not null ? "'limit' goes with 'orbits'."
            : _shoot.Every is { } every && Abilities.TryGetConstant(every, out float between) && !(between >= 0 && float.IsFinite(between)) ? "'every' is not below 0."
            : _shoot.Spread is not (>= 0 and <= 360) ? "'spread' is from 0 to 360 degrees."
            : _shoot.Elevation is not (null or (>= -90 and <= 90)) ? "'elevation' is from -90 to 90 degrees."
            : _shoot.Strays is { } strays && FindFault(strays) is { } fault ? fault
            : IsFromAbove ? FindFaultOfAbove()
            : _shoot.Height is not null || _shoot.Slant != 0 || _shoot.Roof != default ? "'height', 'slant' and 'roof' go with 'from' of 'above'."
            : FindFaultOfAim();

    private string? FindFault(AbilityOrbits orbits)
    {
        const float MostTilt = 90;
        float least = _shoot.What.Definition.Projectile!.Speed / ProjectileCircle.FastestTurn;
        return _shoot != new AbilityShooting { What = _shoot.What, Count = _shoot.Count, Orbits = orbits, Limit = _shoot.Limit, OnHit = _shoot.OnHit } ? "Shots with 'orbits' are aimed at nobody, so beside it they have only 'what', 'count' and 'limit'."
            : !(orbits.Radius > 0 && orbits.Radius >= least && float.IsFinite(orbits.Radius)) ? string.Create(CultureInfo.InvariantCulture, $"The 'radius' of 'orbits' is above 0, and at least {least} m at the speed of '{_shoot.What.Id}'.")
            : orbits.Height is { } height && !float.IsFinite(height) ? "The 'height' of 'orbits' is finite."
            : orbits.Tilt is not (>= -MostTilt and <= MostTilt) ? $"The 'tilt' of 'orbits' is from -{MostTilt} to {MostTilt} degrees."
            : _shoot.Limit is { } limit && Abilities.TryGetConstant(limit, out float most) && !(most >= 1 && float.IsFinite(most)) ? "'limit' is at least 1."
            : null;
    }

    private string? FindFaultOfAbove()
    {
        const float MostSlant = 80;
        EntityProjectile flight = _shoot.What.Definition.Projectile!;
        return _shoot.Height is not { } height ? "'from' of 'above' needs 'height'."
            : !(height > 0 && float.IsFinite(height)) ? "'height' is above 0."
            : _shoot.Slant is not (>= 0 and <= MostSlant) ? $"'slant' is from 0 to {MostSlant} degrees."
            : SeeksNearest ? "'from' of 'above' goes with 'to' of 'target' or 'among'."
            : _shoot.AttachmentPoint is not null || _shoot.Spread != 0 || _shoot.Elevation is not null || _shoot.Strays is not null ? "A shot from above comes down on its target, so it goes without 'attachmentPoint', 'spread', 'elevation' and 'strays'."
            : flight is { Gravity: 0, Acceleration: null } && height / MathF.Cos(_shoot.Slant * MathF.PI / 180) > flight.Speed * flight.Seconds ? $"'{_shoot.What.Id}' flies {flight.Speed * flight.Seconds} m in its time, so from there it does not come down."
            : FindFaultOfAim();
    }

    private string? FindFaultOfAim() =>
        _shoot.From.Thing is { } thing && _abilities.Commands.FindPerson(thing.Value) is not { Role: null } ? $"'{thing}' is not a thing of a level. 'from' is that, a point [x, y, z], 'user', 'target' or 'above'."
            : _shoot.From.Thing is { } nowhere && _abilities.Options.Levels?.Find(nowhere) is { IsVolume: false, What.Definition.Body: null } ? $"'{nowhere}' has neither a body nor a volume, so no shot can begin at it. Use a volume or a point."
            : BeginsAtPlace && _shoot.AttachmentPoint is not null ? "Shots from a place leave its middle, so they go without 'attachmentPoint'."
            : _shoot.From == ShotOrigin.Target && !SeeksNearest ? "Shots pass over whom they begin at, so 'from' of 'target' needs 'to' of 'nearest'."
            : _shoot.Most is not null && !IsShared ? "'most' goes with 'to' of 'among'."
            : _shoot.NeedsSight && !IsShared ? "'needsSight' of a 'shoot' goes with 'to' of 'among'. At the 'target' it is that of the ability, and the 'nearest' is always in a clear line."
            : SeeksNearest || IsShared ? FindFaultOfSeeking()
            : _shoot.Targets is not null || _shoot.Within is not null || _shoot.Prefers is not null ? "'targets', 'within' and 'prefers' go with 'to' of 'nearest' or 'among'."
            : null;

    private string? FindFaultOfSeeking() =>
        _shoot.Within is null ? $"'to' of '{(IsShared ? "among" : "nearest")}' needs 'within'."
            : Abilities.TryGetConstant(_shoot.Within, out float within) && !(within >= 0 && float.IsFinite(within)) ? "'within' is not below 0."
            : _shoot.Prefers is { Count: 0 } ? "'prefers' has no formula."
            : SeeksNearest && (_shoot.Every is not null || _shoot.Spread != 0 || _shoot.Elevation is not null) ? "Each shot flies at another one with 'to' of 'nearest', so it goes without 'every', 'spread' and 'elevation'."
            : _shoot.Targets?.FirstOrDefault(kind => !_abilities.IsKind(kind)) is { } unknown ? _abilities.NameKinds(unknown)
            : null;

    internal static string? FindFault(AbilityStraying strays) =>
        strays.Sideways is null && strays.Upward is null ? "'strays' needs 'sideways' or 'upward'."
            : new[] { strays.Sideways, strays.Upward }.Any(static angle => angle is not null && Abilities.TryGetConstant(angle, out float degrees) && degrees is not (>= 0 and <= 180)) ? "'sideways' and 'upward' are from 0 to 180 degrees."
            : strays.Chance is { } chance && Abilities.TryGetConstant(chance, out float often) && often is not (>= 0 and <= 1) ? "'chance' is from 0 to 1."
            : null;

    /// <summary>Looses those that leave at once.</summary>
    /// <returns>Those that are still to come, for <see cref="LooseNext"/>.</returns>
    public ShotsInTurn Loose(RuleContext rule, in EffectAim aim, FactScope scope)
    {
        ShotsInTurn shots = KeptOf(aim) is { } kept ? new(0, kept.Count, 0) : Count(rule.World, aim.User);
        if (IsShared)
        {
            shots = shots with { Group = FindGroup(rule, aim, shots.Count) };
        }
        return shots with { Next = Loose(rule, aim, scope, shots, 0, shots.Count - shots.Left) };
    }

    /// <summary>Looses the next of the shots that leave one after the other.</summary>
    /// <returns>Those that are still to come after it.</returns>
    public ShotsInTurn LooseNext(RuleContext rule, in EffectAim aim, in ShotsInTurn shots)
    {
        using FactScope scope = _abilities.RentScopeOf(rule.World, aim.User, aim.Target, _ability, aim.Maker);
        int index = shots.Count - shots.Left;
        return shots with { Left = shots.Left - 1, Next = Loose(rule, aim, scope, shots, index, index + 1) };
    }

    /// <summary>How many shots somebody has now, of which all but the first are still to come if they leave one after the other.</summary>
    public ShotsInTurn Count(WorldView world, EntityId user)
    {
        int count = _shoot.Count is { } many ? Math.Max(1, (int)MathF.Round(_abilities.Ask(world, user, _ability, AbilityNumbers.Shots, many))) : 1;
        float every = _shoot.Every is { } between ? _abilities.Evaluate(between, world, user, _ability) : 0;
        return every > 0 && float.IsFinite(every) ? new(Math.Max(every, 1f / world.TicksPerSecond), count, count - 1) : new(0, count, 0);
    }

    /// <summary>The numbers that they have now, for when they leave later.</summary>
    public KeptShots Keep(AbilityPlan plan, FactScope scope, EntityId user, bool isReaction, BlowStart from)
    {
        float Read(Formula? formula, float otherwise) => formula?.Evaluate(scope) ?? otherwise;
        int count = _shoot.Count is { } many ? Math.Max(1, (int)MathF.Round((float)_abilities.GetNumber(scope.World, user, _ability, AbilityNumbers.Shots, many.Evaluate(scope)))) : 1;
        AbilityStraying? strays = _shoot.Strays;
        return new(
            count, Read(_shoot.Within, 0), Math.Max(1, (int)MathF.Round(Read(_shoot.Most, count))),
            strays is null ? default : ProjectileStraying.FromDegrees(Read(strays.Sideways, 0), Read(strays.Upward, 0), Read(strays.Chance, 1)),
            PlannedEffect.Keep(plan, plan.Kept, scope, user, isReaction, from));
    }

    private KeptShots? KeptOf(in EffectAim aim) => aim.Shot?.Shots?[_index];

    /// <summary>How many leave where a shot ends that its user looses now.</summary>
    public int KeepCount(FactScope scope) => _shoot.Count is { } many ? Math.Max(1, (int)MathF.Round(many.Evaluate(scope))) : 1;

    /// <summary>How far those look for somebody that leave where a shot ends which its user looses now, or 0 if they do not.</summary>
    public float KeepWithin(FactScope scope) => _shoot.Within?.Evaluate(scope) ?? 0;

    /// <summary>Whether <see cref="KeepWithin"/> has something to keep.</summary>
    public bool SeeksNearest => _shoot.To == ShotAim.Nearest;

    private bool IsShared => _shoot.To == ShotAim.Among;

    private int? Orbit => _shoot.Orbits is null ? null : _index;

    private bool IsFromAbove => _shoot.From == ShotOrigin.Above;

    /// <summary>Whether the place at which they begin is there, as it always is for those that begin at none.</summary>
    public bool HasPlace(WorldView world) => !BeginsAtPlace || TryFindPlace(world, out _, out _);

    /// <summary>Finds the place at which they begin.</summary>
    /// <param name="world">The world.</param>
    /// <param name="place">The point, or the middle of the thing.</param>
    /// <param name="passesOver">The thing if shots could strike it, or null.</param>
    /// <returns>False if the thing is not in the world.</returns>
    public bool TryFindPlace(WorldView world, out Vector3 place, out EntityId? passesOver)
    {
        (place, passesOver) = (_shoot.From.Point.GetValueOrDefault(), null);
        if (_shoot.From.Thing is not { } name)
        {
            return true;
        }
        if (!world.TryFind(name, out EntityId thing) || world.IsAway(thing))
        {
            return false;
        }
        if (world.TryGetAim(thing, out TargetShape shape))
        {
            (place, passesOver) = (shape.Middle, thing);
            return true;
        }
        return world.TryGetPosition(thing, out place);
    }

    /// <summary>From where they leave: the place, which has to be there, or the user.</summary>
    public Vector3 FindOwnStart(WorldView world, EntityId user, EntityId item, EntityId target, Vector3 point) =>
        BeginsAtPlace && TryFindPlace(world, out Vector3 place, out _) ? place : _abilities.FindShotStart(world, _ability, this, user, item, target, point);

    private BlowStart StartOf(WorldView world, EntityId user, Vector3 from) => BeginsAtPlace ? new(from) : BlowStart.Of(world, user, from);

    // Gives whose turn it is among the group after them.
    private int Loose(RuleContext rule, in EffectAim aim, FactScope scope, in ShotsInTurn shots, int first, int end)
    {
        if (_shoot.Orbits is { } orbits)
        {
            LooseInOrbit(rule, aim, scope, orbits, shots.Count);
            return 0;
        }
        if (SeeksNearest)
        {
            LooseAtNearest(rule, aim, scope, shots.Count);
            return 0;
        }
        WorldView world = rule.World;
        EntityId? passesOver = null;
        if (BeginsAtPlace && !TryFindPlace(world, out _, out passesOver))
        {
            return shots.Next;
        }
        EntityProjectile flight = _shoot.What.Definition.Projectile!;
        // Whoever is struck from above is struck from where the user is, for whatever asks where the blow came from.
        Vector3 own = FindOwnStart(world, aim.User, aim.ShootsWith, aim.Target, aim.Point);
        int next = shots.Next;
        (EntityId target, Vector3 point) = (aim.Target, aim.Point);
        if (IsShared && !TryFindNext(world, aim, own, shots.Group!.Value, ref next, out target, out point))
        {
            return next;
        }
        point = FindLanding(world, aim.User, own, target, point, flight);
        Vector3 from = FindStart(world, aim.User, own, target, point);
        Vector3 velocity = AimAt(world, aim.User, from, target, point, flight);
        using RentedList<RuleParameters> carried = new();
        FindCarried(rule, aim, scope, StartOf(world, aim.User, own), carried.List);
        ProjectileStraying straying = _shoot.Strays is { } strays ? FindStraying(world, aim, strays) : default;
        for (int index = first; index < end; index++)
        {
            if (IsShared && index > first)
            {
                TryFindNext(world, aim, own, shots.Group!.Value, ref next, out target, out point);
                point = FindLanding(world, aim.User, own, target, point, flight);
                from = FindStart(world, aim.User, own, target, point);
                velocity = AimAt(world, aim.User, from, target, point, flight);
            }
            Vector3 way = straying.Turn(ProjectileSpread.Fan(velocity, index, shots.Count, _shoot.Spread * MathF.PI / 180), rule.Random);
            Make(rule, aim.User, from, way, target == aim.User ? default : target, passesOver, carried.List);
        }
        return next;
    }

    // The first begins where the user looks.
    private void LooseInOrbit(RuleContext rule, in EffectAim aim, FactScope scope, AbilityOrbits orbits, int count)
    {
        WorldView world = rule.World;
        EntityId user = aim.User;
        if (_shoot.Limit is { } most)
        {
            int limit = Math.Max(1, (int)MathF.Round(_abilities.Evaluate(most, world, user, _ability)));
            count = Math.Min(count, limit);
            using RentedList<EntityId> present = new();
            FindOrbiting(world, user, _ability, _index, present.List);
            for (int index = 0; index < present.List.Count + count - limit; index++)
            {
                rule.Remove(present.List[index]);
            }
        }
        Vector3 place = world.GetPlace(user).Position;
        Vector3 middle = PlannedEffect.MiddleOf(world, user);
        float facing = world.GetFacing(user);
        using RentedList<RuleParameters> carried = new();
        FindCarried(rule, aim, scope, BlowStart.Of(world, user, middle), carried.List);
        for (int index = 0; index < count; index++)
        {
            float angle = facing + (index * MathF.Tau / count);
            ProjectileCircle circle = new(user, orbits.Radius, orbits.Height ?? middle.Y - place.Y, 0, angle)
            {
                Tilt = orbits.Tilt * MathF.PI / 180,
                TiltsAlong = facing,
                IsHeld = true,
            };
            float side = orbits.IsReversed ? -1 : 1;
            Vector3 velocity = new Vector3(MathF.Cos(angle), 0, -MathF.Sin(angle)) * (side * _shoot.What.Definition.Projectile!.Speed);
            NewEntity made = _abilities.Change(world, user, _abilities.Options.Entities.MakeShot(_shoot.What.Definition, circle.GetPoint(place), velocity, user));
            // The game can have made it faster.
            made = made.Projectile is not { } flying ? made
                : made with { Projectile = flying with { Circle = circle with { RadiansPerSecond = side * MathF.Min(flying.Velocity.Length() / orbits.Radius, ProjectileCircle.FastestTurn) } } };
            rule.Create(made with { Rules = [.. made.Rules, .. carried.List] }, Lasts.ByItself);
        }
    }

    /// <summary>Finds the shots of an ability that circle around their user, the oldest first.</summary>
    /// <param name="world">The world.</param>
    /// <param name="user">The user.</param>
    /// <param name="ability">The ability.</param>
    /// <param name="index">Which of its effects has shot them, or null for any.</param>
    /// <param name="found">Gets them in place of what it has.</param>
    public static void FindOrbiting(WorldView world, EntityId user, AbilityDefinition ability, int? index, List<EntityId> found)
    {
        using RentedList<EntityId> rules = new();
        world.FindCircling(user, found);
        int kept = 0;
        for (int next = 0; next < found.Count; next++)
        {
            EntityId shot = found[next];
            if (IsOf(world, shot, ability, index, rules.List))
            {
                found[kept++] = shot;
            }
        }
        found.RemoveRange(kept, found.Count - kept);
    }

    /// <summary>How many shots of an ability circle around somebody.</summary>
    /// <param name="world">The world.</param>
    /// <param name="user">The user.</param>
    /// <param name="ability">The ability.</param>
    public static int CountOrbiting(WorldView world, EntityId user, AbilityDefinition ability)
    {
        using RentedList<EntityId> found = new();
        FindOrbiting(world, user, ability, index: null, found.List);
        return found.List.Count;
    }

    /// <summary>Whether an ability has shots that circle around the user.</summary>
    /// <param name="ability">The ability, or null for none.</param>
    public static bool HasOrbits(AbilityDefinition? ability) =>
        ability?.Do.Any(static one => one.Shoot?.Orbits is not null || one.Delayed?.Do.Any(static later => later.Shoot?.Orbits is not null) == true) == true;

    private static bool IsOf(WorldView world, EntityId shot, AbilityDefinition ability, int? index, List<EntityId> rules)
    {
        world.FindRules(shot, rules);
        foreach (EntityId rule in rules)
        {
            if (world.GetParameters(rule) is AbilityShot { Orbit: { } orbit } one && one.Ability.Definition.Id == ability.Id && (index is null || orbit == index))
            {
                return true;
            }
        }
        return false;
    }

    private Vector3 FindStart(WorldView world, EntityId user, Vector3 own, EntityId target, Vector3 point) =>
        IsFromAbove ? new ShotFromAbove(_shoot.Height!.Value, _shoot.Slant * MathF.PI / 180, _shoot.Roof == ShotRoof.Below, Radius).GetPoint(world, user, target, point) : own;

    /// <summary>In how many steps a shot from above comes down on a point, or 0 if it does not come from above or its user is not there to shoot it.</summary>
    /// <param name="world">The world.</param>
    /// <param name="user">Who shoots.</param>
    /// <param name="point">The point.</param>
    public int CountStepsFromAbove(WorldView world, EntityId user, Vector3 point)
    {
        EntityProjectile flight = _shoot.What.Definition.Projectile!;
        return IsFromAbove && world.TryGetPlace(user, out _) && ProjectileAim.TryFind(FindStart(world, user, default, default, point), point, flight.Speed, flight.Gravity, out _, out float seconds)
            ? (int)MathF.Ceiling((seconds * world.TicksPerSecond) - 0.001f)
            : 0;
    }

    /// <summary>How long the first of them would fly that leaves after some seconds, until it touches the target, or null if that cannot be foreseen.</summary>
    /// <param name="world">The world.</param>
    /// <param name="aim">Who shoots at what, as both are now.</param>
    /// <param name="after">In how many seconds it leaves. A target that walks goes on until then.</param>
    public float? ForeseeFlight(WorldView world, in EffectAim aim, float after)
    {
        EntityProjectile flight = _shoot.What.Definition.Projectile!;
        if (_shoot.Orbits is not null || SeeksNearest || IsShared || flight.Acceleration is not null || !world.TryGetPlace(aim.User, out _) || aim.Target == aim.User || !HasPlace(world))
        {
            return null;
        }
        using RentedList<NavigationPlace> course = new();
        float speed = aim.Target == default ? 0 : world.GetCourse(aim.Target, after + flight.Seconds, course.List);
        Vector3 drift = GetDrift(world, aim.Target);
        Vector3 own = FindOwnStart(world, aim.User, aim.ShootsWith, default, FindAhead(aim.Point, course.List, speed, drift, after));
        float seconds = 0;
        // Each look aims at where the target is when the shot of the one before arrives.
        const int Looks = 4;
        for (int look = 0; look < Looks; look++)
        {
            Vector3 landing = FindAhead(aim.Point, course.List, speed, drift, after + (_shoot.Leads ? seconds : 0));
            Vector3 from = FindStart(world, aim.User, own, aim.Target, landing);
            if (!ProjectileAim.TryFind(from, landing, flight.Speed, flight.Gravity, out Vector3 velocity, out seconds))
            {
                return null;
            }
            if (look == Looks - 1 || (speed == 0 && drift == Vector3.Zero))
            {
                float touches = Radius + (world.TryGetBody(aim.Target, out CylinderShape body) ? body.Radius : 0);
                return Math.Max(0, seconds - (touches / Math.Max(velocity.Length(), flight.Speed)));
            }
        }
        return seconds;
    }

    // A platform that has arrived in this step carries nobody on.
    private static Vector3 GetDrift(WorldView world, EntityId target) => world.TryGetPlatform(target, out _) ? world.GetPlatformVelocity(target) : Vector3.Zero;

    // Where a point of somebody is after some seconds.
    private static Vector3 FindAhead(Vector3 point, List<NavigationPlace> course, float speed, Vector3 drift, float seconds) =>
        (speed * seconds > 0 ? point - course[0].Position + ProjectileAim.GetPointAhead(CollectionsMarshal.AsSpan(course), speed * seconds) : point) + (drift * seconds);

    private Vector3 AimAt(WorldView world, EntityId user, Vector3 from, EntityId target, Vector3 point, EntityProjectile flight)
    {
        if (IsFromAbove)
        {
            return ProjectileAim.TryFind(from, point, flight.Speed, flight.Gravity, out Vector3 down, out _) ? down : -Vector3.UnitY * flight.Speed;
        }
        Vector3 velocity = target == user ? PlannedEffect.Forward(world, user) * flight.Speed
            : TryLead(world, from, target, point, flight, out Vector3 ahead) ? ahead
            : ProjectileAim.TryFind(from, point, flight.Speed, flight.Gravity, out Vector3 found, out _) ? found
            : ProjectileAim.FindFarthest(from, point, flight.Speed);
        return _shoot.Elevation is { } degrees ? Raise(velocity, PlannedEffect.Forward(world, user), degrees) * flight.Speed : velocity;
    }

    // At what a shot from above comes down. It takes as long wherever that is, unless another roof is there than over the target, so it looks once more from there.
    private Vector3 FindLanding(WorldView world, EntityId user, Vector3 own, EntityId target, Vector3 point, EntityProjectile flight)
    {
        const int Looks = 2;
        if (!IsFromAbove || !IsLed(world, target))
        {
            return point;
        }
        using RentedList<NavigationPlace> course = new();
        float speed = world.GetCourse(target, flight.Seconds, course.List);
        Vector3 drift = GetDrift(world, target);
        Vector3 landing = point;
        for (int look = 0; look < Looks && (speed > 0 || drift != Vector3.Zero) && ProjectileAim.TryFind(FindStart(world, user, own, target, landing), landing, flight.Speed, flight.Gravity, out _, out float seconds); look++)
        {
            landing = point + ProjectileAim.GetPointAhead(CollectionsMarshal.AsSpan(course.List), speed * seconds) - course.List[0].Position + (drift * seconds);
        }
        return landing;
    }

    private bool IsLed(WorldView world, EntityId target) => _shoot.Leads && world.Exists(target) && !world.IsAway(target);

    // Fails for whoever stands, cannot be met or is not there, who are aimed at where they are.
    private bool TryLead(WorldView world, Vector3 from, EntityId target, Vector3 point, EntityProjectile flight, out Vector3 velocity)
    {
        velocity = default;
        if (!IsLed(world, target))
        {
            return false;
        }
        using RentedList<NavigationPlace> course = new();
        float speed = world.GetCourse(target, flight.Seconds, course.List);
        Vector3 drift = GetDrift(world, target);
        return (speed > 0 || drift != Vector3.Zero)
            && ProjectileAim.TryFindAhead(from, CollectionsMarshal.AsSpan(course.List), speed, drift, point - course.List[0].Position, flight.Speed, flight.Gravity, out velocity, out _);
    }

    // The target first, whatever is before it.
    private ImmutableArray<WeakId> FindGroup(RuleContext rule, in EffectAim aim, int count)
    {
        WorldView world = rule.World;
        bool hasTarget = aim.Target != default && aim.Target != aim.User;
        int most = KeptOf(aim) is { } kept ? kept.Most : _shoot.Most is { } many ? Math.Max(1, (int)MathF.Round(_abilities.Evaluate(many, world, aim.User, _ability))) : count;
        Vector3 around = aim.Target != default && world.TryGetAim(aim.Target, out TargetShape shape) ? shape.Middle : aim.Struck?.Middle ?? aim.Point;
        using RentedList<WeakId> passed = new();
        if (hasTarget)
        {
            passed.List.Add(new WeakId(aim.Target));
        }
        using RentedList<(EntityId Who, Vector3 Way)> others = new();
        FindNearest(rule, aim, around, FindOwnStart(world, aim.User, aim.ShootsWith, aim.Target, aim.Point), FindWithin(world, aim), most - passed.List.Count, passed.List, others.List);
        foreach ((EntityId who, _) in others.List)
        {
            passed.List.Add(new WeakId(who));
        }
        return [.. passed.List];
    }

    // Whoever is dead or gone by then, or can no longer be aimed at, is passed over.
    private bool TryFindNext(WorldView world, in EffectAim aim, Vector3 from, ImmutableArray<WeakId> group, ref int next, out EntityId target, out Vector3 point)
    {
        for (int tries = 0; tries < group.Length; tries++)
        {
            WeakId one = group[next];
            next = (next + 1) % group.Length;
            if (world.TryResolve(one, out target) && !world.IsAway(target) && world.TryGetAim(target, out TargetShape shape)
                && (target == aim.Target || _abilities.Fits(world, aim.User, target, _shoot.Targets ?? Enemies, aim.MadeBy)))
            {
                point = target == aim.Target ? aim.Point : IsFromAbove ? shape.Middle : shape.GetStruckPoint(from);
                return true;
            }
        }
        (target, point) = (default, default);
        return false;
    }

    private void LooseAtNearest(RuleContext rule, in EffectAim aim, FactScope scope, int count)
    {
        WorldView world = rule.World;
        using RentedList<WeakId> passed = new();
        Vector3 from;
        EntityId? passesOver = null;
        if (BeginsAtPlace)
        {
            if (!TryFindPlace(world, out from, out passesOver))
            {
                return;
            }
            if (passesOver is { } thing)
            {
                passed.List.Add(new WeakId(thing));
            }
        }
        else if (_shoot.From == ShotOrigin.User)
        {
            from = FindOwnStart(world, aim.User, aim.ShootsWith, aim.Target, aim.Point);
        }
        else if (aim.Target != default || aim.Struck is not null)
        {
            (EntityId who, from) = aim.Target == default ? (aim.Struck!.Value.Who, aim.Struck.Value.Middle)
                : (aim.Target, FindStartAt(world, aim));
            passed.List.Add(new WeakId(who));
            passesOver = who;
        }
        else
        {
            return;
        }
        using RentedList<(EntityId Who, Vector3 Way)> nearest = new();
        FindNearest(rule, aim, from, from, FindWithin(world, aim), count, passed.List, nearest.List);
        if (nearest.List.Count == 0)
        {
            return;
        }
        using RentedList<RuleParameters> carried = new();
        FindCarried(rule, aim, scope, _shoot.From == ShotOrigin.User ? BlowStart.Of(world, aim.User, from) : new(from), carried.List);
        ProjectileStraying straying = _shoot.Strays is { } strays ? FindStraying(world, aim, strays) : default;
        foreach ((EntityId who, Vector3 way) in nearest.List)
        {
            Make(rule, aim.User, from, straying.Turn(way, rule.Random), who, passesOver, carried.List);
        }
    }

    // Whoever they begin at looks where they face, since the shots go to others all around.
    private Vector3 FindStartAt(WorldView world, in EffectAim aim) =>
        _shoot.AttachmentPoint is { } name && _abilities.AttachmentPoints.Find(world, aim.Target, name) is { } found
            ? new ShotStart(found.Offset, Radius).GetPoint(world, aim.Target, world.GetPlace(aim.Target).Position, aim.Target, aim.Point)
            : world.TryGetAim(aim.Target, out TargetShape shape) ? shape.Middle : aim.Point;

    // The best first and of equal ones the nearest to a point, each once. Those who share the shots are aimed at later, so they get no way.
    private void FindNearest(RuleContext rule, in EffectAim aim, Vector3 around, Vector3 from, float within, int count, List<WeakId> passed, List<(EntityId Who, Vector3 Way)> found)
    {
        WorldView world = rule.World;
        found.Clear();
        IReadOnlyList<string> kinds = _shoot.Targets ?? Enemies;
        using RentedList<EntityId> near = new();
        world.FindTargets(around, MathF.Max(0, within), near.List);
        using RentedList<(EntityId Who, float Distance, double Score)> fitting = new();
        foreach (EntityId who in near.List)
        {
            if (who != aim.User && !passed.Contains(new WeakId(who)) && world.TryGetAim(who, out TargetShape shape) && _abilities.Fits(world, aim.User, who, kinds, aim.MadeBy))
            {
                fitting.List.Add((who, Vector3.DistanceSquared(around, shape.GetStruckPoint(around)), Score(world, aim, who, _draws ? rule.Random : null)));
            }
        }
        while (found.Count < count && fitting.List.Count > 0)
        {
            BestTarget best = new();
            int at = 0;
            for (int index = 0; index < fitting.List.Count; index++)
            {
                (EntityId who, float distance, double score) = fitting.List[index];
                if (best.IsBeatenBy(who, distance, score))
                {
                    best.Set(who, distance, score);
                    at = index;
                }
            }
            fitting.List.RemoveAt(at);
            Vector3 way = default;
            if ((IsShared && !_shoot.NeedsSight) || CanReach(world, aim.User, from, best.Who, out way))
            {
                found.Add((best.Who, way));
            }
        }
    }

    private bool CanReach(WorldView world, EntityId user, Vector3 own, EntityId who, out Vector3 way)
    {
        EntityProjectile flight = _shoot.What.Definition.Projectile!;
        world.TryGetAim(who, out TargetShape shape);
        Vector3 from = FindStart(world, user, own, who, shape.Middle);
        Vector3 point = shape.GetStruckPoint(from);
        if (!(ProjectileAim.TryFind(from, point, flight.Speed, flight.Gravity, out way, out _) || _shoot.Elevation is not null) || !world.IsClear(from, who, SolidFor.Shots))
        {
            return false;
        }
        way = TryLead(world, from, who, point, flight, out Vector3 ahead) ? ahead : way;
        return true;
    }

    private double Score(WorldView world, in EffectAim aim, EntityId who, RandomNumbers? random)
    {
        if (_prefers.Length == 0)
        {
            return 0;
        }
        EntityId user = world.Exists(aim.FormulaUser) ? aim.FormulaUser : aim.User;
        // A shot can end when its user is gone, and then nothing can be read of them.
        if (_prefersByUser && !world.Exists(user))
        {
            return 0;
        }
        using FactScope scope = _abilities.RentScopeOf(world, user, who, _ability, aim.Maker);
        aim.LendTo(scope);
        return PlannedEffect.Score(_prefers, scope, random);
    }

    private float FindWithin(WorldView world, in EffectAim aim) => KeptOf(aim)?.Within ?? _abilities.Evaluate(_shoot.Within!, world, aim.User, _ability);

    // What each of the shots that leave together takes along.
    private void FindCarried(RuleContext rule, in EffectAim aim, FactScope scope, BlowStart from, List<RuleParameters> carried)
    {
        WorldView world = rule.World;
        if (KeptOf(aim) is { } kept)
        {
            carried.Add(kept.Hit.Answering(aim.Harm) with { From = from, Orbit = Orbit });
            PlannedEffect.FindCarried(world, rule.Owner, aim.User, from, carried);
            return;
        }
        AbilityPlan plan = _abilities.PlanOf(_ability);
        AbilityShot shot = PlannedEffect.Keep(plan, plan.Kept, scope, aim.User, aim.IsReaction, from).Answering(aim.Harm);
        carried.Add(_shoot.Orbits is null ? shot : shot with { Orbit = _index });
        IReadOnlyList<HarmBonus> bonuses = CombatRules.CarryBonuses(world, aim.MadeBy ?? aim.User, from);
        for (int index = 0; index < bonuses.Count; index++)
        {
            carried.Add(bonuses[index]);
        }
        _abilities.Reactions.CarryReactions(world, aim.User, _ability.Id, from, carried);
    }

    private void Make(RuleContext rule, EntityId user, Vector3 from, Vector3 way, EntityId target, EntityId? passesOver, List<RuleParameters> carried) =>
        Make(rule, user, _shoot.What.Definition.Projectile!.From(from, way, user, target), carried, splitFrom: null, passesOver);

    // Those that leave where another ended say how often that one was turned away, and their user can be gone.
    private void Make(RuleContext rule, EntityId user, in Projectile flight, List<RuleParameters> carried, EntityId? splitFrom, EntityId? passesOver, int? deflections = null)
    {
        EntityDefinition what = _shoot.What.Definition;
        EntityDefinitions entities = _abilities.Options.Entities;
        bool canChange = _abilities.Options.ChangeCreated is not null && (deflections is null || rule.World.Exists(user));
        NewEntity made;
        if (PartsOf(what) is not { } parts)
        {
            made = entities.MakeShot(what, flight.Position, flight.Velocity, flight.Shooter, flight.Target);
        }
        else if (canChange)
        {
            made = new() { States = entities.StatesOfShot(what, parts), Rules = parts.Rules, Projectile = flight };
        }
        else
        {
            // It is asked for with one object, since its lists are read before this ends.
            carried.InsertRange(0, parts.Rules);
            rule.Create(
                new NewEntity { States = entities.StatesOfShot(what, parts), Rules = carried, Projectile = flight with { Deflections = deflections ?? 0 }, SplitFrom = splitFrom, PassesOver = passesOver },
                Lasts.ByItself);
            carried.RemoveRange(0, parts.Rules.Length);
            return;
        }
        made = canChange ? _abilities.Change(rule.World, user, made) : made;
        carried.InsertRange(0, made.Rules);
        rule.Create(
            deflections is not { } turned ? made with { Rules = carried, PassesOver = passesOver }
                : made with { Projectile = made.Projectile is { } flying ? flying with { Deflections = turned } : null, Rules = carried, SplitFrom = splitFrom },
            Lasts.ByItself);
        carried.RemoveRange(0, made.Rules.Count);
    }

    private ShotParts? PartsOf(EntityDefinition what)
    {
        PartsOfDefinition? known = _parts;
        if (!ReferenceEquals(known?.Of, what))
        {
            _parts = known = new(what, _abilities.Options.Entities.FindPartsOfShots(what));
        }
        return known!.Parts;
    }

    private sealed record PartsOfDefinition(EntityDefinition Of, ShotParts? Parts);

    private ProjectileStraying FindStraying(WorldView world, in EffectAim aim, AbilityStraying strays)
    {
        if (KeptOf(aim) is { } kept)
        {
            return kept.Straying;
        }
        EntityId user = aim.User;
        float Read(Formula? formula, float otherwise) => formula is null ? otherwise : _abilities.Evaluate(formula, world, user, _ability);
        return ProjectileStraying.FromDegrees(Read(strays.Sideways, 0), Read(strays.Upward, 0), Read(strays.Chance, 1));
    }

    /// <summary>Looses them where the shot that does this has ended, with the numbers that it has kept.</summary>
    public void Split(RuleContext rule, in EffectAim aim)
    {
        WorldView world = rule.World;
        AbilityShot kept = aim.Shot!;
        EntityProjectile flight = _shoot.What.Definition.Projectile!;
        Vector3 from = FindStart(world, aim, flight.Radius);
        Vector3 velocity = Raise(aim.Point - aim.From, aim.Point - (kept.From?.Point ?? aim.Point), _shoot.Elevation ?? 0) * flight.Speed;
        using RentedList<RuleParameters> carried = new();
        carried.List.Add(kept with { From = new(from), SplitBy = _index });
        PlannedEffect.FindCarried(world, rule.Owner, aim.User, new BlowStart(from), carried.List);
        int count = kept.Counts![_index];
        using RentedList<(EntityId Who, Vector3 Way)> nearest = new();
        if (SeeksNearest)
        {
            using RentedList<WeakId> passed = new();
            if (!_shoot.Again)
            {
                world.FindStruck(rule.Owner, passed.List);
            }
            FindNearest(rule, aim, from, from, kept.Within![_index], count, passed.List, nearest.List);
            count = nearest.List.Count;
        }
        int deflections = world.TryGetProjectile(rule.Owner, out Projectile ended) ? ended.Deflections : 0;
        for (int index = 0; index < count; index++)
        {
            (EntityId target, Vector3 way) = SeeksNearest ? nearest.List[index] : (default, ProjectileSpread.Fan(velocity, index, count, _shoot.Spread * MathF.PI / 180));
            Make(rule, aim.User, flight.From(from, way, aim.User, target), carried.List, _shoot.Again ? null : rule.Owner, passesOver: null, deflections);
        }
    }

    // Off the surface, but not into somebody who stands there or into another wall. Where the shot ended there is neither.
    private static Vector3 FindStart(WorldView world, in EffectAim aim, float radius)
    {
        if (aim.Normal == Vector3.Zero)
        {
            return aim.Point;
        }
        Vector3 nearest = aim.Point - (aim.Normal * (AbilityShotRule.FromWall - Clearance));
        using RentedList<EntityId> near = new();
        world.FindTargets(aim.Point, radius, near.List);
        near.List.Remove(aim.Target);
        return near.List.Count == 0 && world.IsClear(nearest, aim.Point, SolidFor.Shots) ? aim.Point : nearest;
    }

    // The direction of a way made level, or of another one if that goes straight up or down, and then raised by an angle.
    private static Vector3 Raise(Vector3 way, Vector3 otherwise, float degrees)
    {
        const float LeastLevel = 1e-3f;
        Vector3 level = way with { Y = 0 };
        level = level.Length() > LeastLevel * way.Length() ? level : otherwise with { Y = 0 };
        level = level.LengthSquared() > 0 ? Vector3.Normalize(level) : Vector3.UnitZ;
        (float up, float ahead) = MathF.SinCos(degrees * MathF.PI / 180);
        return (level * ahead) + (Vector3.UnitY * up);
    }
}
