// Alpha-blended, camera-facing soft particle (dust, smoke, pollen). Colour and alpha come
// from the particle system (COLOR). Lit by nothing: the colour is used as given.
shader_type spatial;
render_mode unshaded, blend_mix, cull_disabled, depth_draw_never, shadows_disabled;

uniform float energy = 1.0;
uniform float shape = 0.0; // reserved, keeps the parameter set equal to vfx_add

void vertex() {
	mat4 mv = VIEW_MATRIX * mat4(INV_VIEW_MATRIX[0], INV_VIEW_MATRIX[1], INV_VIEW_MATRIX[2], MODEL_MATRIX[3]);
	mv = mv * mat4(vec4(length(MODEL_MATRIX[0].xyz), 0.0, 0.0, 0.0), vec4(0.0, length(MODEL_MATRIX[1].xyz), 0.0, 0.0),
		vec4(0.0, 0.0, length(MODEL_MATRIX[2].xyz), 0.0), vec4(0.0, 0.0, 0.0, 1.0));
	MODELVIEW_MATRIX = mv;
	MODELVIEW_NORMAL_MATRIX = mat3(mv);
}

void fragment() {
	vec2 d = (UV - 0.5) * 2.0;
	float a = smoothstep(1.0, 0.25, length(d));
	ALBEDO = COLOR.rgb * energy;
	ALPHA = COLOR.a * a;
}
