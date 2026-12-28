// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

shader_type canvas_item;

// Draws the ground and the pictures of a map as far as they are explored. The corners are the X and Z of the world.

// To which degree each square is explored.
uniform sampler2D degrees : filter_linear, repeat_disable;
// Where they lie, in metres: the least X and Z, and the width and depth. The outermost squares are beyond the floor.
uniform vec4 squares;
// Whether this is the ground, whose UV says where a corner of a border goes. Otherwise it is a picture.
uniform bool is_ground = false;
uniform vec4 ground_color : source_color;
uniform vec4 border_color : source_color;
uniform float border_pixels;
uniform float unexplored_opacity;

varying vec2 place;
varying float border;

void vertex() {
	place = VERTEX;
	border = 0.0;
	if (is_ground) {
		border = step(0.5, dot(UV, UV));
		VERTEX += UV * border_pixels * 0.5 / length(MODEL_MATRIX[0].xy);
	}
}

void fragment() {
	vec2 at = (place - squares.xy) / squares.zw;
	// A picture that goes on over another floor is drawn there with what is explored of that one.
	vec2 beyond = is_ground ? vec2(0.0) : 1.0 / vec2(textureSize(degrees, 0));
	bool is_inside = all(greaterThanEqual(at, beyond)) && all(lessThan(at, 1.0 - beyond));
	float degree = is_inside ? smoothstep(0.0, 1.0, texture(degrees, at).r) : 0.0;
	COLOR = is_ground ? mix(ground_color, border_color, border) : texture(TEXTURE, UV);
	COLOR.a *= mix(is_inside ? unexplored_opacity : 0.0, 1.0, degree);
}
