// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Rules;

/// <summary>Something that can happen in a world, such as a transfer of gold. Like a <see cref="Rule"/>, one object serves
/// every time, so it has no fields that change.</summary>
[NoAllocation]
public abstract class Operation
{
    private protected Operation()
    {
    }

    /// <summary>Whether it is normal that this is refused, as for a blow whose target has died meanwhile. The log then has it at
    /// a lower level.</summary>
    protected internal virtual bool IsOftenRefused => false;

    internal abstract OperationRequests CreateRequests(string name);
}
