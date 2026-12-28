// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Actors;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Items;

/// <summary>What is paid in a <see cref="MoveItems"/>, by the request itself and by whoever asks for a payment.</summary>
internal sealed class SettledPayments
{
    public static readonly SettledPayments None = new();

    /// <summary>What each payment comes to.</summary>
    public IReadOnlyList<AmountPaid> All { get; private init; } = [];

    /// <summary>What each has more or less in the end.</summary>
    public IReadOnlyList<(EntityId Who, Amount Amount, double By)> Sums { get; private init; } = [];

    /// <summary>Why it cannot be paid, or null.</summary>
    public Refusal? Refusal { get; private init; }

    public static SettledPayments Of(in MoveItems request, WorldView world)
    {
        if (request.Payments is not { Count: > 0 } && request.PaymentBy == default)
        {
            return None;
        }
        using RentedList<Payment> rented = new();
        List<Payment> payments = rented.List;
        payments.AddRange(request.Payments ?? []);
        for (int index = 0; index < payments.Count; index++)
        {
            if (IsMistaken(payments[index]))
            {
                return Refused(CannotPay);
            }
        }
        int own = payments.Count;
        if (request.PaymentBy != default)
        {
            if (world.AskPayment(request, payments) is { } refusal)
            {
                return Refused(refusal);
            }
            for (int index = own; index < payments.Count; index++)
            {
                if (IsMistaken(payments[index]))
                {
                    return Refused(CannotPay);
                }
            }
        }
        if (request.Agreed is { } agreed && FindWorse(SumUp(payments[own..]), SumUp(agreed)) is { } worse)
        {
            return Refused(worse);
        }
        return Settle(request, payments, world);
    }

    /// <summary>What these payments bring to an amount of somebody, or take if it is below 0.</summary>
    public double GetSum(EntityId who, Amount amount)
    {
        for (int index = 0; index < Sums.Count; index++)
        {
            if (Sums[index].Who == who && Sums[index].Amount == amount)
            {
                return Sums[index].By;
            }
        }
        return 0;
    }

    private static Refusal CannotPay => Refusal.Mistake("nobody can pay that");

    private static SettledPayments Refused(Refusal why) => new() { Refusal = why };

    private static bool IsMistaken(in Payment payment) =>
        payment.Amount is null or Life || !(payment.By > 0 && double.IsFinite(payment.By)) || payment.From == payment.To;

    private static SettledPayments Settle(in MoveItems request, List<Payment> payments, WorldView world)
    {
        List<(EntityId Who, Amount Amount, double By)> sums = SumUp(payments);
        foreach ((EntityId who, Amount amount, _) in sums)
        {
            if (!world.Has(who, amount))
            {
                return Refused(Refusal.Mistake("they have no '{Subject}'", who, amount));
            }
        }
        List<AmountPaid> all = [];
        // Broken numbers can come out a hair above the most, so these are not asked for room again.
        List<(EntityId Who, Amount Amount)> filled = [];
        for (int index = 0; index < payments.Count; index++)
        {
            Payment payment = payments[index];
            double left = 0;
            if (payment.PaysWhatFits && payment.To != default)
            {
                int at = sums.FindIndex(sum => sum.Who == payment.To && sum.Amount == payment.Amount);
                double over = world.Get(payment.To, payment.Amount) + sums[at].By - world.GetMaximum(payment.To, payment.Amount);
                left = filled.Contains((payment.To, payment.Amount)) ? 0 : Math.Clamp(over, 0, payment.By);
                if (left > 0 && left == over)
                {
                    filled.Add((payment.To, payment.Amount));
                }
                Add(sums, payment.To, payment.Amount, -left);
                Add(sums, payment.From, payment.Amount, left);
            }
            all.Add(new(payment.From, payment.To, payment.Amount, payment.By - left, left, request.By, request.Cause));
        }
        foreach ((EntityId who, Amount amount, double by) in sums)
        {
            double after = world.Get(who, amount) + by;
            if (after < 0)
            {
                return Refused(Refusal.With("they have not enough of '{Subject}'", kind: ItemRefusals.NotEnough, about: who, subject: amount));
            }
            if (by > 0 && after > world.GetMaximum(who, amount) && !filled.Contains((who, amount)))
            {
                return Refused(Refusal.With("they have no room for more of '{Subject}'", kind: ItemRefusals.NoRoom, about: who, subject: amount));
            }
        }
        return new() { All = all, Sums = sums };
    }

    // The first who would have less than was agreed.
    private static Refusal? FindWorse(List<(EntityId Who, Amount Amount, double By)> now, List<(EntityId Who, Amount Amount, double By)> agreed)
    {
        foreach ((EntityId who, Amount amount, _) in now.Concat(agreed))
        {
            double by = now.Find(sum => sum.Who == who && sum.Amount == amount).By;
            if (by < agreed.Find(sum => sum.Who == who && sum.Amount == amount).By)
            {
                return Refusal.With("the price is another one now", kind: ItemRefusals.PriceChanged, about: who, subject: amount, number: by);
            }
        }
        return null;
    }

    private static List<(EntityId Who, Amount Amount, double By)> SumUp(IReadOnlyList<Payment> payments)
    {
        List<(EntityId Who, Amount Amount, double By)> sums = [];
        for (int index = 0; index < payments.Count; index++)
        {
            Payment payment = payments[index];
            Add(sums, payment.From, payment.Amount, -payment.By);
            Add(sums, payment.To, payment.Amount, payment.By);
        }
        return sums;
    }

    private static void Add(List<(EntityId Who, Amount Amount, double By)> sums, EntityId who, Amount amount, double by)
    {
        if (who == default)
        {
            return;
        }
        for (int index = 0; index < sums.Count; index++)
        {
            if (sums[index].Who == who && sums[index].Amount == amount)
            {
                sums[index] = sums[index] with { By = sums[index].By + by };
                return;
            }
        }
        sums.Add((who, amount, by));
    }
}
