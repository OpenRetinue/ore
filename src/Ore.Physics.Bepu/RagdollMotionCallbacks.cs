// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using BepuPhysics;
using BepuUtilities;

namespace Ore.Physics.Bepu;

/// <summary>Gravity, and a little damping so that limbs come to rest.</summary>
internal struct RagdollMotionCallbacks : IPoseIntegratorCallbacks
{
    private const float LinearDamping = 0.03f;
    private const float AngularDamping = 0.03f;

    private Vector<float> _fall;
    private Vector<float> _linear;
    private Vector<float> _angular;

    public readonly AngularIntegrationMode AngularIntegrationMode => AngularIntegrationMode.Nonconserving;

    public readonly bool AllowSubstepsForUnconstrainedBodies => false;

    public readonly bool IntegrateVelocityForKinematics => false;

    public readonly void Initialize(Simulation simulation)
    {
    }

    public void PrepareForIntegration(float dt)
    {
        _fall = new Vector<float>(-Gravity.MetersPerSecondSquared * dt);
        _linear = new Vector<float>(MathF.Pow(1 - LinearDamping, dt));
        _angular = new Vector<float>(MathF.Pow(1 - AngularDamping, dt));
    }

    public readonly void IntegrateVelocity(
        Vector<int> bodyIndices,
        Vector3Wide position,
        QuaternionWide orientation,
        BodyInertiaWide localInertia,
        Vector<int> integrationMask,
        int workerIndex,
        Vector<float> dt,
        ref BodyVelocityWide velocity)
    {
        velocity.Linear.Y += _fall;
        velocity.Linear *= _linear;
        velocity.Angular *= _angular;
    }
}
