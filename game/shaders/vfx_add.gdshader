// Additive, camera-facing particle (sparks, flashes, glows). Colour and alpha come from the
// particle system (COLOR); "energy" above 1 pushes it into the glow threshold.
// shape: 0 = soft disc, 1 = four-point star.
shader_type spatial;
render_mode unshaded, blend_add, cull_disabled, depth_draw_never, shadows_disabled;

uniform float energy = 2.0;
uniform float shape = 0.0;

void vertex() {
	// Billboard that keeps the particle's scale.
	mat4 mv = VIEW_MATRIX * mat4(INV_VIEW_MATRIX[0], INV_VIEW_MATRIX[1], INV_VIEW_MATRIX[2], MODEL_MATRIX[3]);
	mv = mv * mat4(vec4(length(MODEL_MATRIX[0].xyz), 0.0, 0.0, 0.0), vec4(0.0, length(MODEL_MATRIX[1].xyz), 0.0, 0.0),
		vec4(0.0, 0.0, length(MODEL_MATRIX[2].xyz), 0.0), vec4(0.0, 0.0, 0.0, 1.0));
	MODELVIEW_MATRIX = mv;
	MODELVIEW_NORMAL_MATRIX = mat3(mv);
}

void fragment() {
	vec2 d = (UV - 0.5) * 2.0;
	float disc = smoothstep(1.0, 0.15, length(d));
	float star = clamp(1.0 - pow(abs(d.x), 0.5) - pow(abs(d.y), 0.5), 0.0, 1.0) * 3.0;
	float a = mix(disc, clamp(star, 0.0, 1.0), shape);
	ALBEDO = COLOR.rgb * energy;
	ALPHA = COLOR.a * a;
}
