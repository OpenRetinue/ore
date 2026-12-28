// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Navigation;
using Ore.Simulation.Movement;
using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <content>Lists for the host how the bodies have changed. It compares them all with the step before, so that no way to come to
/// rest can be forgotten.</content>
internal sealed partial class RuleRunner
{
    private readonly List<BodyChange> _bodyChanges = [];
    private readonly Dictionary<EntityId, SeenBody> _seenBodies = [];

    // Since the last list: where bodies were put, and how fast they went by themselves after that.
    private readonly Dictionary<EntityId, (NavigationPlace Place, float Facing)> _putBodies = [];
    internal Dictionary<EntityId, Vector3> OwnVelocities { get; } = [];
    internal Dictionary<EntityId, BodyChangeCauses> OtherCauses { get; } = [];
    private long _listsMade;

    public IReadOnlyList<BodyChange> BodyChanges => _bodyChanges;

    /// <param name="timePassed">Whether bodies can have come to rest since the last list.</param>
    public void ListBodyChanges(bool timePassed)
    {
        _bodyChanges.Clear();
        _listsMade++;
        foreach (EntityId body in Store.With(_schema.Place))
        {
            if (!Exists(body) || IsAway(body))
            {
                continue;
            }
            NavigationPlace place = Store.Get(body, _schema.Place);
            float facing = Store.Get(body, _schema.Facing);
            SeenBody seen = _seenBodies.GetValueOrDefault(body);
            bool isPut = _putBodies.TryGetValue(body, out (NavigationPlace Place, float Facing) before);
            if (!isPut)
            {
                before = (seen.Place, seen.Facing);
            }
            Vector3 velocity = OwnVelocities.GetValueOrDefault(body);
            bool isChanging = place != before.Place || facing != before.Facing || velocity != Vector3.Zero;
            if (isPut || isChanging || (seen.IsChanging && timePassed))
            {
                BodyChangeCauses causes = (isPut ? BodyChangeCauses.Put : BodyChangeCauses.None)
                    | (velocity != Vector3.Zero ? BodyChangeCauses.ByItself : BodyChangeCauses.None)
                    | OtherCauses.GetValueOrDefault(body);
                _bodyChanges.Add(new(body, causes, before.Place, before.Facing, place, facing, velocity));
            }
            _seenBodies[body] = new(place, facing, isChanging || (seen.IsChanging && !timePassed), _listsMade);
        }
        foreach ((EntityId body, SeenBody seen) in _seenBodies)
        {
            if (seen.List != _listsMade)
            {
                _bodyChanges.Add(
                    new(body, BodyChangeCauses.Gone, seen.Place, seen.Facing, seen.Place, seen.Facing, Vector3.Zero));
                _seenBodies.Remove(body);
            }
        }
        _putBodies.Clear();
        OwnVelocities.Clear();
        OtherCauses.Clear();
    }

    internal void AddCause(EntityId body, BodyChangeCauses cause) => OtherCauses[body] = OtherCauses.GetValueOrDefault(body) | cause;

    internal void NotePut(EntityId body)
    {
        _putBodies[body] = (Store.Get(body, _schema.Place), Store.Get(body, _schema.Facing));
        OwnVelocities.Remove(body);
        OtherCauses.Remove(body);
        Volumes.NotePutForVolumes(body);
    }

    private readonly record struct SeenBody(NavigationPlace Place, float Facing, bool IsChanging, long List);
}
