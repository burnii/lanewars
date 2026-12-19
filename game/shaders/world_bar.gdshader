// Health and progress bars above units and buildings. One quad per bar in a MultiMesh:
// the instance transform carries the position and (as scale) the size in metres, the instance
// colour is the fill colour, custom.r the filled fraction, custom.g the lost part that still
// drains (shown paler). The quad always faces the camera. Its size on screen is the one it has
// at 'reference_distance' (the default zoom); closer than that it grows only down to 'near_scale'
// of its size in metres, so close-ups are not covered in bars.
shader_type spatial;
render_mode unshaded, cull_disabled, depth_test_disabled, shadows_disabled, skip_vertex_transform;

uniform float reference_distance = 60.0;
uniform float near_scale = 0.5;
uniform vec4 back_color : source_color = vec4(0.05, 0.06, 0.09, 0.85);
uniform vec4 edge_color : source_color = vec4(0.0, 0.0, 0.0, 0.9);

varying vec2 size_m;
varying float fraction;
varying float drain;

void vertex() {
	vec3 origin = MODEL_MATRIX[3].xyz;
	float w = length(MODEL_MATRIX[0].xyz);
	float h = length(MODEL_MATRIX[1].xyz);
	float dist = length(origin - CAMERA_POSITION_WORLD);
	float grow = max(near_scale, dist / reference_distance);
	vec3 right = INV_VIEW_MATRIX[0].xyz;
	vec3 up = INV_VIEW_MATRIX[1].xyz;
	vec3 world = origin + right * VERTEX.x * w * grow + up * VERTEX.y * h * grow;
	VERTEX = (VIEW_MATRIX * vec4(world, 1.0)).xyz;
	NORMAL = vec3(0.0, 0.0, 1.0);
	size_m = vec2(w, h);
	fraction = INSTANCE_CUSTOM.r;
	drain = INSTANCE_CUSTOM.g;
}

void fragment() {
	// Border of constant thickness relative to the bar's height.
	float border = 0.16;
	float bx = border * size_m.y / size_m.x;
	bool edge = UV.x < bx || UV.x > 1.0 - bx || UV.y < border || UV.y > 1.0 - border;
	float x = (UV.x - bx) / (1.0 - 2.0 * bx);
	vec3 fill = COLOR.rgb * mix(1.15, 0.8, UV.y);
	vec4 c = back_color;
	if (x < fraction) c = vec4(fill, 1.0);
	else if (x < fraction + drain) c = vec4(mix(fill, vec3(1.0), 0.65), 1.0);
	if (edge) c = edge_color;
	ALBEDO = c.rgb;
	ALPHA = c.a;
}
