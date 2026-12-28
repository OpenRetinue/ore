// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Rules;

/// <summary>A rule for something that its owner does and that an order may interrupt, such as a swing or a step. It ends when the
/// owner goes down, dies or leaves, unless <see cref="Rule{TParameters}.GetLifetime"/> says otherwise. In a line it always goes to
/// the end, so it waits for the one that still runs. It is refused if the rule that asks for it sleeps or has ended when it lands,
/// such as an order that was replaced meanwhile. It ends too when the rule of its owner that attached it is cancelled, and goes on
/// when that ends for another reason.</summary>
public interface IAction
{
    /// <summary>Whether a use that has begun ends since an order arrives for its owner. By default it does. It is asked about every
    /// order that arrives, also when the one that started it is gone. One that has not begun ends without being asked. An order is
    /// any other rule that comes into a line of the owner, so a game with several lines looks at the parameters. It is asked about
    /// none that renews another or goes to the end of its line. Its answer may not change anything, since the order may still be
    /// refused, or somebody only wants to know, as with <see cref="WorldView.Check(in Attach)"/>.</summary>
    /// <param name="action">The use.</param>
    /// <param name="order">What arrives.</param>
    bool EndsFor(PresentRule action, in Attach order) => true;
}
