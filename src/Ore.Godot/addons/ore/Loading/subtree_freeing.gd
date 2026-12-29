# This Source Code Form is subject to the terms of the Mozilla Public
# License, v. 2.0. If a copy of the MPL was not distributed with this
# file, You can obtain one at https://mozilla.org/MPL/2.0/.

# The walk of SubtreeFreeing.cs. In C# each node that it looks at would get an object of its own for the garbage collector,
# and a large scene enough of them for a pause. It is compiled with the settings of the game, which may turn each warning of
# GDScript into an error, so it is typed throughout.
extends RefCounted

var _most_nodes: int
var _freeing: Array = []

# Roots that are not disabled yet, and the way down to where the first of them is, with the child that is next in each.
var _active: Array = []
var _path: Array = []
var _next: Array[int] = []


func _init(most_nodes: int) -> void:
	_most_nodes = most_nodes


func add(root: Node) -> void:
	_hide(root)
	if root.is_inside_tree() and _count_below(root, _most_nodes + 1) > _most_nodes:
		_active.push_back(root)
	else:
		_disable(root)
	_freeing.push_back(root)


func remove_all() -> void:
	_active.clear()
	_path.clear()
	_next.clear()
	for index: int in range(_freeing.size() - 1, -1, -1):
		var entry: Variant = _freeing[index]
		if not is_instance_valid(entry):
			continue
		var node: Node = entry
		if node.is_inside_tree():
			node.get_parent().remove_child(node)


# Returns whether anything is left to free.
func step(budget_usec: int) -> bool:
	var start: int = Time.get_ticks_usec()
	while _disable_next() and Time.get_ticks_usec() - start < budget_usec:
		pass
	var freed: bool = false
	while not freed or Time.get_ticks_usec() - start < budget_usec:
		if _freeing.is_empty():
			return false
		var entry: Variant = _freeing.back()
		# Whoever holds the parent may have freed it, such as with the scene of the game.
		if not is_instance_valid(entry):
			_freeing.pop_back()
			continue
		var top: Node = entry
		var count: int = top.get_child_count()
		if count == 0:
			_freeing.pop_back()
			var parent: Node = top.get_parent()
			if parent != null:
				parent.remove_child(top)
			top.free()
			freed = true
			continue
		var child: Node = top.get_child(count - 1)
		if _count_below(child, _most_nodes + 1) > _most_nodes:
			_freeing.push_back(child)
			continue
		top.remove_child(child)
		child.free()
		freed = true
	return not _freeing.is_empty()


# From the first child on, since the freeing begins with the last. A node comes after all below it, and Godot does not go into
# those that are disabled already.
func _disable_next() -> bool:
	while true:
		if _path.is_empty():
			if _active.is_empty():
				return false
			_path.push_back(_active.pop_front())
			_next.push_back(0)
		var entry: Variant = _path.back()
		if not is_instance_valid(entry):
			_path.pop_back()
			_next.pop_back()
			continue
		var node: Node = entry
		var next: int = _next.back()
		if next >= node.get_child_count():
			_path.pop_back()
			_next.pop_back()
			_disable(node)
			return true
		_next[-1] = next + 1
		var child: Node = node.get_child(next)
		if _count_below(child, _most_nodes + 1) > _most_nodes:
			_path.push_back(child)
			_next.push_back(0)
			continue
		_disable(child)
		return true
	return false


# Each node that Godot pauses resets the interpolation of all below it, also of what is disabled already, unless that is off.
func _disable(node: Node) -> void:
	node.physics_interpolation_mode = Node.PHYSICS_INTERPOLATION_MODE_OFF
	node.process_mode = Node.PROCESS_MODE_DISABLED


func _hide(node: Node) -> void:
	if node is Node3D:
		(node as Node3D).visible = false
		return
	if node is CanvasItem:
		(node as CanvasItem).visible = false
		return
	for child: Node in node.get_children():
		_hide(child)


# No further than to the limit, since a scene can have thousands.
func _count_below(node: Node, limit: int) -> int:
	var children: int = node.get_child_count()
	var count: int = children
	var index: int = 0
	while index < children and count < limit:
		count += _count_below(node.get_child(index), limit - count)
		index += 1
	return count
