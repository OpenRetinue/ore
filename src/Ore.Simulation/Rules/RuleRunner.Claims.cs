// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <content>Keeps what rules claim, and tells what becomes of it.</content>
internal sealed partial class RuleRunner
{
    private static readonly Refusal AskerEnded = new("the rule that asked for it has ended") { Kind = new("ore:asker-ended") };
    private static readonly Refusal HeldByOther = new("somebody else has it") { Kind = new("ore:taken") };

    private readonly ClaimIndex[] _claims;

    // Who takes part while rules are asked to refuse one claim of several.
    private readonly Participants _claiming;

    // What has changed and was not told yet.
    private readonly List<EntityId> _losers = [];
    private readonly List<(EntityId Target, ClaimKind Kind)> _touchedConditions = [];
    private readonly List<(EntityId Target, ClaimKind Kind, EntityId Rule, bool IsReleased)> _claimNews = [];

    private const int LongestControl = 8;

    // Those on their way back, whose conditions are compared once all that waited for them has landed.
    private readonly HashSet<EntityId> _returning = [];

    // Those for whom that was asked for already.
    private readonly HashSet<EntityId> _comparing = [];

    public ReadOnlySpan<HeldClaim> ClaimsOn(EntityId target, ClaimKind kind)
    {
        ThrowIfAskedToChange(target, kind.Target);
        return IndexOf(kind).Of(target);
    }

    [NoAllocation]
    public bool CanTarget(EntityId who, EntityId target) =>
        _schema.Untargetable is not { } untargetable || ClaimsOn(target, untargetable).IsEmpty || who == target
            || (TryGetGroup(target, out EntityId group) && TryGetGroup(who, out EntityId own) && own == group);

    // Two who begin to control each other at the same moment close a circle, in which each keeps the own side.
    [NoAllocation]
    public EntityId GetSideOf(EntityId who)
    {
        if (_schema.Controlled is not { } controlled)
        {
            return who;
        }
        EntityId side = who;
        for (int step = 0; step < LongestControl; step++)
        {
            ReadOnlySpan<HeldClaim> claims = ClaimsOn(side, controlled);
            EntityId by = claims.IsEmpty ? default : SourceOf(claims[^1].Rule);
            if (!Exists(by))
            {
                return side;
            }
            side = by;
        }
        return who;
    }

    public bool IsControl(ClaimKind kind) => kind == _schema.Controlled;

    [NoAllocation]
    public float GetTimeScale()
    {
        float slowest = 1;
        if (_schema.TimeScale is { } kind)
        {
            foreach (float scale in ClaimValuesOn(World, kind))
            {
                slowest = Math.Min(slowest, scale);
            }
        }
        return slowest;
    }

    public ReadOnlySpan<T> ClaimValuesOn<T>(EntityId target, ClaimKind<T> kind)
        where T : unmanaged
    {
        ThrowIfAskedToChange(target, kind.Target);
        return ((ClaimIndex<T>)IndexOf(kind)).ValuesOf(target);
    }

    private ClaimIndex IndexOf(ClaimKind kind) =>
        kind.Index < _claims.Length && _schema.Claims[kind.Index] == kind
            ? _claims[kind.Index]
            : throw new ArgumentException($"The claim '{kind}' is not declared.", nameof(kind));

    public Request<Claimed> AskToClaim(scoped ReadOnlySpan<Claim> claims, EntityId asker)
    {
        ThrowIfLastCall("a claim");
        ThrowIfTooLate(asker, "a claim", ~SleepReasons.None);
        if (claims.IsEmpty)
        {
            throw new ArgumentException("There is nothing to claim.", nameof(claims));
        }
        ClaimSet wanted = ClaimSet.From(claims);
        CheckAskedClaims(wanted);
        return AskFor(_schema.Claim, new ClaimRequest(asker, wanted), asker);
    }

    public void AskToRelease(ClaimKind kind, EntityId target, EntityId asker)
    {
        ArgumentNullException.ThrowIfNull(kind);
        IndexOf(kind);
        AskedChanges.Add((target, kind.Target));
        Ask(new RuleRequest(RuleRequestKind.Release, target, asker) { Claim = kind });
    }

    private void CheckAskedClaims(ClaimSet claims)
    {
        for (int index = 0; index < claims.Count; index++)
        {
            Claim claim = claims[index];
            if (claim.Kind is null)
            {
                throw new ArgumentException("A claim has no kind.", nameof(claims));
            }
            IndexOf(claim.Kind);
            if (IsRule(claim.Target))
            {
                throw new ArgumentException($"{claim.Target} is a rule, which cannot be claimed.", nameof(claims));
            }
            if (claim.Kind.Options.HoldsTarget && claim.Target == _world)
            {
                throw new ArgumentException($"'{claim.Kind}' holds its target, and the world cannot be held.", nameof(claims));
            }
            for (int other = 0; other < index; other++)
            {
                if (claims[other].Kind == claim.Kind && claims[other].Target == claim.Target)
                {
                    throw new ArgumentException($"'{claim.Kind}' of {claim.Target} is claimed twice at once.", nameof(claims));
                }
            }
        }
    }

    public Refusal? CheckClaims(in ClaimRequest request) =>
        Exists(request.Rule)
            ? CheckClaims(
                request.Rule, OwnerOf(request.Rule), SourceOf(request.Rule), request.Claims, SleepReasonsOf(request.Rule))
            : AskerEnded;

    // Without reasons, the claims will not be taken, and only those who can refuse them are asked.
    private Refusal? CheckClaims(in Attach attach, SleepReasons? reasons) =>
        CheckClaims(attach.Use, attach.Owner, attach.Source ?? default, attach.Claims, reasons);

    // Why a rule cannot have one of them, or null. What will be set aside at once is checked when the rule wakes.
    private Refusal? CheckClaims(EntityId use, EntityId owner, EntityId source, ClaimSet claims, SleepReasons? reasons)
    {
        foreach (Claim claim in claims)
        {
            _claiming.Begin(RuleSchema.ClaimName);
            _claiming.AddTarget(claim.Target);
            _claiming.Source = claim.Target == owner ? source : owner;
            // One that was asked for in the same call is not known to be a rule until it has landed.
            Refusal? refusal = !Exists(claim.Target) ? Refusal.Gone
                : IsRule(claim.Target) ? new Refusal("a rule cannot be claimed") { IsMistake = true }
                : Questions.AskToRefuse(_claiming, new Claiming(claim, owner, _claiming.Source));
            if (refusal is null && reasons is { } sleeping && claim.Kind.CountsDuring(sleeping))
            {
                refusal = FindMisfit(use, claim, takesOver: true);
            }
            if (refusal is not null)
            {
                return SaysWhy ? refusal with { Claim = claim, NamesClaim = true } : refusal;
            }
        }
        return null;
    }

    private Refusal? FindMisfit(EntityId use, in Claim claim, bool takesOver)
    {
        ClaimIndex present = IndexOf(claim.Kind);
        if (claim.Kind.Options.IsExclusive)
        {
            foreach (HeldClaim held in present.Of(claim.Target))
            {
                if (held.Rule != use && !GivesWay(held.Rule, use) && (!takesOver || held.Priority >= claim.Priority))
                {
                    return HeldByOther;
                }
            }
        }
        return claim.Kind.CheckFit(present, _givesWay ??= GivesWay, use, claim, View);
    }

    // Whether the claims of a rule do not count against another one, since it ends or sleeps once that has its own.
    private bool GivesWay(EntityId holder, EntityId use) =>
        _givingWay.Contains(holder) || (Competes(holder, use) && !KeepsItsClaims(holder));

    /// <summary>Gives a rule its claims, after they were checked.</summary>
    internal void TakeClaims(EntityId use, ClaimSet claims)
    {
        foreach (Claim claim in claims)
        {
            EntityId entity = StoreClaim(use, claim);
            ForgetLoss(use, claim);
            bool didCount = IndexOf(claim.Kind).Remove(claim.Target, use) >= 0;
            if (!claim.Kind.CountsDuring(SleepReasonsOf(use)))
            {
                continue;
            }
            Count(entity, use, claim.Kind, claim.Target);
            if (didCount)
            {
                _claimNews.Add((claim.Target, claim.Kind, use, IsReleased: false));
            }
        }
    }

    // Lets a claim count from now on, and takes it from whoever has an exclusive one.
    private void Count(EntityId claim, EntityId use, ClaimKind kind, EntityId target)
    {
        ClaimIndex index = IndexOf(kind);
        if (kind.Options.IsExclusive && index.Of(target) is [HeldClaim before, ..])
        {
            index.Remove(target, before.Rule);
            EntityId lost = FindClaim(before.Rule, kind, target);
            // A weaker one of the same stack only sets it aside.
            if (!GivesWay(before.Rule, use))
            {
                Lose(lost, before.Rule, kind, target, ClaimLossReason.Taken, use);
            }
        }
        index.Add(Store, claim, target, HeldClaimOf(claim, use));
        Touch(target, kind);
    }

    // The loss stays in the storage until the rule has heard of it, which may fall asleep before that.
    private void Lose(
        EntityId claim, EntityId use, ClaimKind kind, EntityId target, ClaimLossReason reason, EntityId newHolder = default)
    {
        Store.Clear(claim, kind.Target);
        Store.Set(claim, _schema.LostClaim, new LostClaim(kind.Name, new WeakId(target), reason, new WeakId(newHolder)));
        if (!_losers.Contains(use))
        {
            _losers.Add(use);
        }
    }

    private EntityId StoreClaim(EntityId use, in Claim claim)
    {
        EntityId entity = FindClaim(use, claim.Kind, claim.Target);
        if (entity == default)
        {
            entity = Store.Create();
            Store.Link(entity, _schema.ClaimOf, use);
            Store.Link(entity, claim.Kind.Target, claim.Target);
            Store.Set(entity, _schema.Order, _nextOrder++);
        }
        Store.Set(entity, _schema.Priority, claim.Priority);
        claim.Kind.GiveValueTo(Store, entity, claim);
        return entity;
    }

    // A rule that has claimed the same again need not hear that it lost it.
    private void ForgetLoss(EntityId use, in Claim claim)
    {
        List<EntityId> claims = ListClaims(use);
        foreach (EntityId held in claims)
        {
            if (Store.TryGet(held, _schema.LostClaim, out LostClaim lost)
                && lost.Kind == claim.Kind.Name
                && lost.Target.Target == claim.Target)
            {
                Store.Remove(held);
            }
        }
        ReturnList(claims);
    }

    private HeldClaim HeldClaimOf(EntityId claim, EntityId use) =>
        new(use, OwnerOf(use), Store.Get(claim, _schema.Priority)) { Order = Store.Get(claim, _schema.Order) };

    private void Touch(EntityId target, ClaimKind kind)
    {
        if (!_touchedConditions.Contains((target, kind)))
        {
            _touchedConditions.Add((target, kind));
        }
        NoteOtherChange(target);
        Raise(target, _schema.ChangeAspects.Claims);
        if (kind.Options.HoldsTarget || StopsAny(kind, target))
        {
            SettleLater(target);
        }
        if (kind == _schema.Controlled || (kind.Options.HoldsTarget && _schema.GroupOptions?.CanLead is not null))
        {
            SettleGroupOf(target);
        }
    }

    private void StopCounting(EntityId use, ClaimKind kind, EntityId target)
    {
        if (IndexOf(kind).Remove(target, use) >= 0)
        {
            PartFromOthers(use, kind);
            if (kind.Options.TellsRelease)
            {
                _claimNews.Add((target, kind, use, IsReleased: true));
            }
            Touch(target, kind);
        }
    }

    // Whoever stood between two others can stand in them.
    private void PartFromOthers(EntityId use, ClaimKind kind)
    {
        if (kind == _schema.OverlapsAround && OwnerOf(use) is var owner && Store.Has(owner, _schema.Place))
        {
            Store.Set(owner, _schema.PushSeconds, GroundRunner.PushSeconds);
        }
    }

    /// <summary>Turns the places around somebody whom a platform turns, for those who hold them and ride with them. Whoever stands beside the platform keeps their place.</summary>
    internal void TurnPlacesAround(EntityId target, EntityId platform, float turn)
    {
        foreach (ClaimKind<PlaceAround> kind in _schema.PlacesAround)
        {
            var index = (ClaimIndex<PlaceAround>)IndexOf(kind);
            ReadOnlySpan<HeldClaim> held = index.Of(target);
            for (int place = 0; place < held.Length; place++)
            {
                EntityId use = held[place].Rule;
                if (!Platforms.TryGetPlatform(held[place].Owner, out EntityId below) || below != platform)
                {
                    continue;
                }
                PlaceAround turned = index.ValuesOf(target)[place].Turned(turn);
                index.Change(target, place, turned);
                Store.Set(FindClaim(use, kind, target), kind.Value, turned);
                if (_schema.Approaching is { } approaching && Store.TryGet(use, approaching, out ApproachState state) && state.Place is { } own)
                {
                    Store.Set(use, approaching, state with { Place = own.Turned(turn) });
                }
            }
        }
    }

    private EntityId FindClaim(EntityId use, ClaimKind kind, EntityId target)
    {
        foreach (EntityId claim in Store.Sources(use, _schema.ClaimOf))
        {
            if (Store.TryGetTarget(claim, kind.Target, out EntityId claimed) && claimed == target)
            {
                return claim;
            }
        }
        return default;
    }

    private (ClaimKind Kind, EntityId Target) DescribeClaim(EntityId claim)
    {
        foreach (ClaimKind kind in _schema.Claims)
        {
            if (Store.TryGetTarget(claim, kind.Target, out EntityId target))
            {
                return (kind, target);
            }
        }
        throw new InvalidOperationException($"{claim} is not a claim.");
    }

    private ClaimKind FindClaimKind(string name)
    {
        foreach (ClaimKind kind in _schema.Claims)
        {
            if (kind.Name == name)
            {
                return kind;
            }
        }
        throw new InvalidOperationException($"There is no claim kind '{name}'.");
    }

    private int CompareClaimOrder(EntityId left, EntityId right) => Store.Get(left, _schema.Order).CompareTo(Store.Get(right, _schema.Order));

    // In the order in which they were claimed.
    private List<EntityId> ListClaims(EntityId use)
    {
        List<EntityId> claims = ListSources(use, _schema.ClaimOf);
        if (claims.Count > 1)
        {
            claims.Sort(_byClaimOrder ??= CompareClaimOrder);
        }
        return claims;
    }

    private void LandRelease(in RuleRequest request)
    {
        EntityId claim = Exists(request.Asker) ? FindClaim(request.Asker, request.Claim!, request.Entity) : default;
        if (claim != default)
        {
            StopCounting(request.Asker, request.Claim!, request.Entity);
            Store.Remove(claim);
        }
    }

    private void ReleaseClaims(EntityId use)
    {
        List<EntityId> claims = ListClaims(use);
        foreach (EntityId claim in claims)
        {
            if (!Store.Has(claim, _schema.LostClaim))
            {
                (ClaimKind kind, EntityId target) = DescribeClaim(claim);
                StopCounting(use, kind, target);
            }
            Store.Remove(claim);
        }
        ReturnList(claims);
    }

    // Sets aside what does not count while a rule sleeps, and takes the rest up again. That pushes nobody out.
    private void AdjustClaims(EntityId use, SleepReasons reasons)
    {
        List<EntityId> claims = ListClaims(use);
        foreach (EntityId claim in claims)
        {
            if (Store.Has(claim, _schema.LostClaim))
            {
                continue;
            }
            (ClaimKind kind, EntityId target) = DescribeClaim(claim);
            if (!kind.CountsDuring(reasons))
            {
                StopCounting(use, kind, target);
            }
            else if (!Counts(use, kind, target))
            {
                Claim again = kind.Read(Store, claim, target, Store.Get(claim, _schema.Priority));
                if (FindMisfit(use, again, takesOver: false) is null)
                {
                    Count(claim, use, kind, target);
                }
                else
                {
                    Lose(claim, use, kind, target, ClaimLossReason.NoLongerFits);
                }
            }
        }
        ReturnList(claims);
    }

    private bool Counts(EntityId use, ClaimKind kind, EntityId target)
    {
        foreach (HeldClaim held in IndexOf(kind).Of(target))
        {
            if (held.Rule == use)
            {
                return true;
            }
        }
        return false;
    }

    private void TellLosses(EntityId use)
    {
        if (!IsAwake(use) || _waking.ContainsKey(use))
        {
            return;
        }
        List<EntityId> claims = ListClaims(use);
        foreach (EntityId claim in claims)
        {
            if (Store.TryGet(claim, _schema.LostClaim, out LostClaim lost))
            {
                ClaimKind kind = FindClaimKind(lost.Kind);
                Store.Remove(claim);
                TellRule(use, new ClaimLost(kind, lost.Target.Target, lost.Reason, lost.NewHolder.Target));
            }
        }
        ReturnList(claims);
    }

    private void LoseClaimsOn(EntityId removed)
    {
        foreach (ClaimKind kind in _schema.Claims)
        {
            List<EntityId> claims = ListSources(removed, kind.Target);
            foreach (EntityId claim in claims)
            {
                Store.TryGetTarget(claim, _schema.ClaimOf, out EntityId use);
                IndexOf(kind).Remove(removed, use);
                PartFromOthers(use, kind);
                Lose(claim, use, kind, removed, ClaimLossReason.TargetGone);
            }
            ReturnList(claims);
        }
    }

    internal bool IsHeld(EntityId entity)
    {
        foreach (ClaimKind kind in _schema.HoldingClaims)
        {
            if (!IndexOf(kind).Of(entity).IsEmpty)
            {
                return true;
            }
        }
        return false;
    }

    // Nothing lands while this is told, so nothing is added to it.
    private void TellClaimChanges()
    {
        // Whoever wakes hears first that it is awake, which lands before anything else that waits.
        if (_waking.Count > 0 || _losers.Count + _touchedConditions.Count + _claimNews.Count == 0)
        {
            return;
        }
        Landing.Begin(RuleSchema.ClaimName);
        foreach (EntityId rule in _losers)
        {
            TellLosses(rule);
        }
        _losers.Clear();
        foreach ((EntityId target, ClaimKind kind) in _touchedConditions)
        {
            TellCondition(target, kind);
        }
        _touchedConditions.Clear();
        foreach ((EntityId target, ClaimKind kind, EntityId rule, bool isReleased) in _claimNews)
        {
            if (isReleased)
            {
                TellWhoeverTakesPart(target, new ClaimReleased(kind, rule));
            }
            else
            {
                TellWhoeverTakesPart(target, new ClaimChanged(kind, rule));
            }
        }
        _claimNews.Clear();
    }

    private void TellCondition(EntityId target, ClaimKind kind)
    {
        bool has = !IndexOf(kind).Of(target).IsEmpty;
        if (!Exists(target) || IsAway(target) || _returning.Contains(target) || has == Store.Has(target, kind.Told))
        {
            return;
        }
        if (has)
        {
            Store.Set(target, kind.Told);
            TellWhoeverTakesPart(target, new ConditionBegan(kind));
        }
        else
        {
            Store.Clear(target, kind.Told);
            TellWhoeverTakesPart(target, new ConditionEnded(kind));
        }
    }

    private void LandConditions(EntityId returned)
    {
        _returning.Remove(returned);
        _comparing.Remove(returned);
        foreach (ClaimKind kind in _schema.Claims)
        {
            Touch(returned, kind);
        }
    }

    /// <summary>Takes up a claim that is in the storage already, after a load.</summary>
    public void RegisterClaim(EntityId claim)
    {
        if (Store.Has(claim, _schema.LostClaim))
        {
            return;
        }
        Store.TryGetTarget(claim, _schema.ClaimOf, out EntityId use);
        (ClaimKind kind, EntityId target) = DescribeClaim(claim);
        if (kind.CountsDuring(SleepReasonsOf(use)))
        {
            IndexOf(kind).Add(Store, claim, target, HeldClaimOf(claim, use));
        }
    }
}
