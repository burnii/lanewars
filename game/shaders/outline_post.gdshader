// Optional screen-space silhouette outline (world/Look.cs, SetOutline). A full-screen quad
// compares the depth of each pixel with its neighbours and darkens background pixels that sit
// right next to something clearly nearer to the camera. The line is drawn on the background
// side, so small units keep all their own pixels.
// Off by default: see docs/CLIENT.md, "Outline or rim", for the comparison that decided it.
shader_type spatial;
render_mode unshaded, depth_test_disabled, depth_draw_never, cull_disabled, blend_mix, fog_disabled, shadows_disabled;

uniform sampler2D depth_tex : hint_depth_texture, filter_nearest, repeat_disable;
uniform float thickness = 1.25;          // pixels
uniform float strength = 0.55;
uniform float depth_threshold = 0.45;    // metres of depth step that count as a silhouette
uniform vec3 line_color : source_color = vec3(0.07, 0.08, 0.16);

void vertex() {
	POSITION = vec4(VERTEX.xy, 1.0, 1.0);
}

float view_depth(vec2 uv, mat4 inv_proj) {
	float d = texture(depth_tex, uv).r;
	vec4 v = inv_proj * vec4(uv * 2.0 - 1.0, d, 1.0);
	return -v.z / v.w;
}

void fragment() {
	vec2 px = thickness / VIEWPORT_SIZE;
	float c = view_depth(SCREEN_UV, INV_PROJECTION_MATRIX);
	float n = min(
		min(view_depth(SCREEN_UV + vec2(px.x, 0.0), INV_PROJECTION_MATRIX), view_depth(SCREEN_UV - vec2(px.x, 0.0), INV_PROJECTION_MATRIX)),
		min(view_depth(SCREEN_UV + vec2(0.0, px.y), INV_PROJECTION_MATRIX), view_depth(SCREEN_UV - vec2(0.0, px.y), INV_PROJECTION_MATRIX)));
	float d = min(
		min(view_depth(SCREEN_UV + px * 0.7071, INV_PROJECTION_MATRIX), view_depth(SCREEN_UV - px * 0.7071, INV_PROJECTION_MATRIX)),
		min(view_depth(SCREEN_UV + vec2(px.x, -px.y) * 0.7071, INV_PROJECTION_MATRIX), view_depth(SCREEN_UV + vec2(-px.x, px.y) * 0.7071, INV_PROJECTION_MATRIX)));
	float step_depth = c - min(n, d);
	// Scale the threshold with distance so the sloping ground far away never counts as an edge.
	float threshold = depth_threshold * max(1.0, c / 60.0);
	float edge = smoothstep(threshold, threshold * 2.0, step_depth);
	ALBEDO = line_color;
	ALPHA = edge * strength;
}
