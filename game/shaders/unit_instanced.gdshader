// GPU-instanced, GPU-skinned units (render/InstancedUnitRenderer.cs, baked by render/UnitBaker.cs).
//
// Mesh channels:   CUSTOM0 = 4 palette indices, CUSTOM1 = 4 weights,
//                  CUSTOM2 = (team mask, roughness, metallic, emission), CUSTOM3 = albedo (sRGB)
// Per instance:    COLOR           = team colour (linear rgb), a = opacity (1 = solid)
//                  INSTANCE_CUSTOM = (row of current pose, row of previous pose, blend 0..1 towards
//                                     the previous pose, hit flash 0..1)
// bone_tex:        one row per baked frame, three texels per palette entry (rows of a 3x4 matrix).
//                  Linear filtering along the rows interpolates between frames.
shader_type spatial;
render_mode cull_back, diffuse_lambert, specular_schlick_ggx;

uniform sampler2D bone_tex : filter_linear, repeat_disable;
uniform vec2 bone_tex_size = vec2(72.0, 64.0);
uniform float team_glow = 0.12;
uniform float glow_albedo = 0.2;
uniform vec3 flash_color : source_color = vec3(1.0, 0.96, 0.85);
// Optional rim light for silhouette readability (0 = off). Set by the renderer.
uniform float rim_strength = 0.0;
uniform vec3 rim_color : source_color = vec3(1.0, 0.95, 0.8);

varying vec3 v_albedo;
varying vec4 v_mat;
varying float v_flash;
varying float v_opacity;
varying vec3 v_team;

vec3 srgb_to_linear(vec3 c) {
	return mix(c / 12.92, pow((c + 0.055) / 1.055, vec3(2.4)), step(vec3(0.04045), c));
}

void bone_rows(float entry, float v, out vec4 r0, out vec4 r1, out vec4 r2) {
	float u = (entry * 3.0 + 0.5) / bone_tex_size.x;
	float du = 1.0 / bone_tex_size.x;
	r0 = textureLod(bone_tex, vec2(u, v), 0.0);
	r1 = textureLod(bone_tex, vec2(u + du, v), 0.0);
	r2 = textureLod(bone_tex, vec2(u + 2.0 * du, v), 0.0);
}

void vertex() {
	vec4 anim = INSTANCE_CUSTOM;
	float va = (anim.x + 0.5) / bone_tex_size.y;
	float vb = (anim.y + 0.5) / bone_tex_size.y;
	bool blend = anim.z > 0.003;

	vec3 pos = vec3(0.0);
	vec3 nrm = vec3(0.0);
	vec4 vin = vec4(VERTEX, 1.0);
	for (int i = 0; i < 4; i++) {
		float w = CUSTOM1[i];
		if (w <= 0.0) {
			continue;
		}
		vec4 r0, r1, r2;
		bone_rows(CUSTOM0[i], va, r0, r1, r2);
		if (blend) {
			vec4 q0, q1, q2;
			bone_rows(CUSTOM0[i], vb, q0, q1, q2);
			r0 = mix(r0, q0, anim.z);
			r1 = mix(r1, q1, anim.z);
			r2 = mix(r2, q2, anim.z);
		}
		pos += w * vec3(dot(r0, vin), dot(r1, vin), dot(r2, vin));
		nrm += w * vec3(dot(r0.xyz, NORMAL), dot(r1.xyz, NORMAL), dot(r2.xyz, NORMAL));
	}
	VERTEX = pos;
	NORMAL = normalize(nrm);

	v_albedo = srgb_to_linear(CUSTOM3.rgb);
	v_mat = CUSTOM2;
	v_flash = anim.w;
	v_team = COLOR.rgb;
	v_opacity = COLOR.a;
}

void fragment() {
	// Death fade: ordered dither instead of alpha blending, so units stay in the opaque pass.
	if (v_opacity < 0.999) {
		ivec2 px = ivec2(FRAGCOORD.xy) & ivec2(3);
		const mat4 bayer = mat4(
			vec4(0.0, 12.0, 3.0, 15.0), vec4(8.0, 4.0, 11.0, 7.0),
			vec4(2.0, 14.0, 1.0, 13.0), vec4(10.0, 6.0, 9.0, 5.0));
		if (v_opacity <= (bayer[px.x][px.y] + 0.5) / 16.0) {
			discard;
		}
	}

	// Same rule as team_color.gdshader: team surfaces are team colour x baked shading value.
	float team = v_mat.x;
	vec3 albedo = mix(v_albedo, v_team * v_albedo, team);
	// "Glow" surfaces: the baker stores the emission colour as the surface colour and the
	// energy in v_mat.w; the lit part of such a surface is kept dark, as in the source material.
	float glowing = step(0.001, v_mat.w);
	vec3 emission = v_team * team_glow * team + v_albedo * v_mat.w;
	albedo *= mix(1.0, glow_albedo, glowing);

	if (rim_strength > 0.0) {
		float rim = pow(1.0 - clamp(dot(NORMAL, VIEW), 0.0, 1.0), 3.0);
		emission += rim_color * rim * rim_strength;
	}

	albedo = mix(albedo, flash_color, v_flash * 0.6);
	emission += flash_color * v_flash * 0.8;

	ALBEDO = albedo;
	EMISSION = emission;
	ROUGHNESS = v_mat.y;
	METALLIC = v_mat.z;
	SPECULAR = 0.3;
}
