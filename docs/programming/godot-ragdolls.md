# Bodies that fall in Godot

A kind of character whose [`death`](../content/bodies.md) is a ragdoll falls in the simulation. Give `BodyModels` the `EntityDefinitions`, and its models follow the bones. `SkeletonWriter` makes the skeleton file from a model, and `PoseWriter` the file of the poses from which a fall begins.

A game that draws its bodies itself gives each skeleton a `LimpBones`, and calls its `Follow` after each step:

```csharp
public partial class OwnBody(WorldHost host, EntityId who, SkeletonDefinition bones, Skeleton3D skeleton, Node3D sword) : Node3D
{
    private LimpBones _limp = null!;

    public override void _Ready()
    {
        AddChild(skeleton);
        AddChild(sword);
        _limp = new LimpBones(skeleton, bones, body: this);
        host.Stepped += Follow;
    }

    public override void _ExitTree() => host.Stepped -= Follow;

    public override void _Process(double delta) =>
        sword.GlobalTransform = skeleton.GetGlobalTransformInterpolated() * _limp.FindGlobalPose(skeleton.FindBone("hand"));

    private void Follow(World world) => _limp.Follow(world.View, who);
}
```

- **The clips** may go on meanwhile. Bones that the definition does not name keep the pose that the clip gives them. As long as `IsShown` is true, the others are drawn where the world has them, or on the way there or back.
- **Modifiers of your own**, such as the scripts of scenes, count in the pose from which the bones go: switch off those that add to the clip after the call of `Follow` and before the next picture. For that pose they run once more, with a `delta` of 0.
- **`SecondsIn` and `SecondsOut`** say how long the way into a fall and the way back to the clips take.
- **`FindGlobalPose`** gives a bone as it is drawn, in the skeleton. `Skeleton3D.GetBoneGlobalPose` gives that of the clip. A `BoneAttachment3D` follows the drawn bone by itself.
- **A fall begins** in the pose of the clip only if the world knows it: write the poses with `PoseWriter`, and give `AddRagdolls` a `clipOf`.
