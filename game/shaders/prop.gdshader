// Flat-palette material for code-made geometry (placeholders, provisional dressing):
// albedo comes from the vertex colour (sRGB), no textures. Optional wind sway for foliage:
// vertices move with height above the instance origin, so trunks stay planted.
shader_type spatial;
render_mode cull_back, diffuse_lambert, specular_schlick_ggx;

uniform float sway_amount = 0.0;   // metres of sway per metre of height
uniform float sway_speed = 1.2;
uniform float roughness = 0.9;
uniform float specular = 0.25;
uniform vec3 tint : source_color = vec3(1.0);
// 1 = light the surface as if it pointed straight up (grass blades then shade like the ground
// they stand on instead of going dark on the side away from the sun).
uniform float normal_up = 0.0;
// 1 = vertex colours are sRGB (code-made meshes), 0 = linear (models from the art pipeline).
uniform float vertex_color_srgb = 1.0;

vec3 srgb_to_linear(vec3 c) {
	return mix(c / 12.92, pow((c + 0.055) / 1.055, vec3(2.4)), step(vec3(0.04045), c));
}

void vertex() {
	COLOR.rgb = mix(COLOR.rgb, srgb_to_linear(COLOR.rgb), vertex_color_srgb);
	NORMAL = normalize(mix(NORMAL, vec3(0.0, 1.0, 0.0), normal_up));
	if (sway_amount > 0.0) {
		vec3 origin = MODEL_MATRIX[3].xyz;
		float phase = origin.x * 0.35 + origin.z * 0.27;
		float h = max(VERTEX.y, 0.0);
		float s = sin(TIME * sway_speed + phase) * 0.6 + sin(TIME * sway_speed * 2.3 + phase * 1.7) * 0.4;
		// Sway in world X/Z regardless of the instance's own rotation.
		vec3 offset_world = vec3(s, 0.0, s * 0.6) * sway_amount * h;
		VERTEX += (inverse(MODEL_MATRIX) * vec4(offset_world, 0.0)).xyz;
	}
}

void fragment() {
	ALBEDO = COLOR.rgb * tint;
	ROUGHNESS = roughness;
	SPECULAR = specular;
	METALLIC = 0.0;
}
