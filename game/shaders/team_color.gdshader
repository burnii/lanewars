// Replaces the material named "TeamColor" on units and buildings (ARCHITECTURE.md §6).
// One instance per side is shared by every model of that side (render/TeamColors.cs).
// Albedo = team colour x vertex colour: on team surfaces the art pipeline bakes a grey shading
// value (ambient occlusion, gradients, two-tone stripes) into COLOR_0, linear (ART_BIBLE.md §3).
shader_type spatial;
render_mode cull_back, diffuse_lambert, specular_schlick_ggx;

uniform vec3 team_color : source_color = vec3(0.247, 0.435, 0.847);
uniform float roughness = 0.75;
uniform float specular = 0.3;
// A little self-illumination keeps the team colour readable inside shadows.
uniform float glow = 0.12;
uniform float use_vertex_value = 1.0;

void fragment() {
	ALBEDO = team_color * mix(vec3(1.0), COLOR.rgb, use_vertex_value);
	EMISSION = team_color * glow;
	ROUGHNESS = roughness;
	SPECULAR = specular;
	METALLIC = 0.0;
}
