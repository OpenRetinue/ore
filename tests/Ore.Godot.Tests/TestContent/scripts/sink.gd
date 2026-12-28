extends SkeletonModifier3D

var body


func _process_modification_with_delta(_delta: float) -> void:
	var skeleton := get_skeleton()
	var hips := skeleton.find_bone("hips")
	var depth: float = body.Steps[-1].Parameters["depth"] * minf(body.Seconds, 1.0)
	skeleton.set_bone_pose_position(hips, skeleton.get_bone_pose_position(hips) + Vector3.DOWN * depth)
