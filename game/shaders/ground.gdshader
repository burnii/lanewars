// Battlefield ground: stylized grass, a worn dirt lane, two base yards and the build grid.
// Everything is computed from world position, so the mesh is one big plane and the layout
// (lane and zone rectangles) comes from uniforms set by world/Battlefield.cs.
// Index 0 = low-X half (player 0), index 1 = high-X half (player 1); each half has its own
// colours so the two races can look different.
shader_type spatial;
render_mode cull_back, diffuse_lambert, specular_disabled;

uniform sampler2D noise_tex : filter_linear_mipmap_anisotropic, repeat_enable;

// Rectangles as (centre.x, centre.z, half.x, half.z) in world metres.
uniform vec4 lane_rect = vec4(40.0, 0.0, 40.0, 8.0);
uniform vec4 zone0_rect = vec4(-12.0, 0.0, 12.0, 8.0);
uniform vec4 zone1_rect = vec4(92.0, 0.0, 12.0, 8.0);
uniform float mid_x = 40.0;
uniform float side_blend = 9.0;

group_uniforms side0;
uniform vec3 grass_light_0 : source_color = vec3(0.42, 0.56, 0.24);
uniform vec3 grass_dark_0 : source_color = vec3(0.24, 0.40, 0.20);
uniform vec3 dirt_light_0 : source_color = vec3(0.71, 0.58, 0.40);
uniform vec3 dirt_dark_0 : source_color = vec3(0.50, 0.38, 0.26);
uniform vec3 yard_0 : source_color = vec3(0.66, 0.60, 0.50);
uniform vec3 accent_0 : source_color = vec3(0.95, 0.88, 0.55);
group_uniforms side1;
uniform vec3 grass_light_1 : source_color = vec3(0.30, 0.55, 0.36);
uniform vec3 grass_dark_1 : source_color = vec3(0.16, 0.36, 0.28);
uniform vec3 dirt_light_1 : source_color = vec3(0.56, 0.50, 0.38);
uniform vec3 dirt_dark_1 : source_color = vec3(0.36, 0.32, 0.25);
uniform vec3 yard_1 : source_color = vec3(0.34, 0.44, 0.33);
uniform vec3 accent_1 : source_color = vec3(0.79, 0.65, 0.91);
group_uniforms;

// Build grid (placement mode). Alpha 0 hides it completely.
uniform float cell_size = 2.0;
uniform float grid_alpha_0 = 0.0;
uniform float grid_alpha_1 = 0.0;
uniform vec3 grid_color : source_color = vec3(0.91, 0.76, 0.48);
// Footprint preview: rectangle (centre.x, centre.z, half.x, half.z) and colour (alpha 0 = off).
uniform vec4 preview_rect = vec4(0.0);
uniform vec4 preview_color : source_color = vec4(0.0);

varying vec3 wpos;

float sd_box(vec2 p, vec2 half_size) {
	vec2 d = abs(p) - half_size;
	return length(max(d, vec2(0.0))) + min(max(d.x, d.y), 0.0);
}

// Anti-aliased grid lines of a zone; returns (line, border, inside).
vec3 zone_grid(vec2 p, vec4 rect, float aa) {
	float d = sd_box(p - rect.xy, rect.zw);
	float inside = 1.0 - smoothstep(-aa, aa, d);
	vec2 gp = (p - (rect.xy - rect.zw)) / cell_size;
	vec2 dl = abs(fract(gp + 0.5) - 0.5) * cell_size; // metres to the nearest grid line
	float w = max(0.035, aa * 0.75);
	float line = 1.0 - smoothstep(w - aa * 0.75, w + aa * 0.75, min(dl.x, dl.y));
	// Thin lines far away would shimmer: fade them instead.
	line *= clamp(0.06 / max(aa, 1e-4), 0.25, 1.0);
	float bw = max(0.09, aa * 1.2);
	float border = 1.0 - smoothstep(bw - aa, bw + aa, abs(d));
	return vec3(line * inside, border, inside);
}

void vertex() {
	wpos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

void fragment() {
	vec2 p = wpos.xz;

	float n_low = texture(noise_tex, p * 0.0061 + vec2(0.13, 0.71)).r;  // big patches
	float n_mid = texture(noise_tex, p * 0.023 + vec2(0.37, 0.05)).g;   // clumps
	float n_hi = texture(noise_tex, p * 0.083).b;                       // strokes
	float n_fine = texture(noise_tex, p * 0.37).a;                      // speckle (fades with mips)
	float n_edge = texture(noise_tex, p * 0.041 + vec2(0.61, 0.29)).r;

	// Which half of the field: 0 = player 0 side, 1 = player 1 side, with a ragged seam.
	float side = smoothstep(-side_blend, side_blend, p.x - mid_x + (n_low - 0.5) * 14.0 + (n_mid - 0.5) * 6.0);
	vec3 grass_light = mix(grass_light_0, grass_light_1, side);
	vec3 grass_dark = mix(grass_dark_0, grass_dark_1, side);
	vec3 dirt_light = mix(dirt_light_0, dirt_light_1, side);
	vec3 dirt_dark = mix(dirt_dark_0, dirt_dark_1, side);
	vec3 yard_col = mix(yard_0, yard_1, side);
	vec3 accent = mix(accent_0, accent_1, side);

	// --- Grass: painted patches, then lighter and darker strokes on top.
	float patch = smoothstep(0.40, 0.60, n_low * 0.55 + n_mid * 0.45);
	vec3 grass = mix(grass_dark, grass_light, patch);
	float stroke_l = smoothstep(0.60, 0.66, n_hi);
	float stroke_d = smoothstep(0.38, 0.32, n_hi);
	grass = mix(grass, grass_light * 1.10, stroke_l * 0.40);
	grass = mix(grass, grass_dark * 0.86, stroke_d * 0.40);
	grass *= 0.93 + 0.14 * n_fine;
	// Sparse flower-coloured speckle.
	float speck = smoothstep(0.80, 0.84, n_fine) * smoothstep(0.52, 0.62, n_mid);
	grass = mix(grass, accent, speck * 0.55);

	// --- Lane and yards.
	float wobble = (n_edge - 0.5) * 2.6 + (n_hi - 0.5) * 0.9;
	float d_lane = sd_box(p - lane_rect.xy, lane_rect.zw - vec2(0.0, 0.7));
	float d_z0 = sd_box(p - zone0_rect.xy, zone0_rect.zw + vec2(0.6));
	float d_z1 = sd_box(p - zone1_rect.xy, zone1_rect.zw + vec2(0.6));
	float d_zone = min(d_z0, d_z1);
	float d_path = min(d_lane, d_zone) + wobble;
	float ragged = (n_fine - 0.5) * 0.9;
	float path = 1.0 - smoothstep(-0.30, 0.30, d_path + ragged);

	// Dirt: lighter where it is walked most (centre of the lane), darker and damp at the rim.
	float across = abs(p.y - lane_rect.y) / max(lane_rect.w, 0.001);
	float worn = smoothstep(1.05, 0.15, across + (n_mid - 0.5) * 0.5);
	vec3 dirt = mix(dirt_dark, dirt_light, worn * 0.75 + n_low * 0.25);
	dirt = mix(dirt, dirt_dark * 0.92, smoothstep(0.40, 0.33, n_hi) * 0.40);
	dirt = mix(dirt, dirt_light * 1.07, smoothstep(0.62, 0.68, n_hi) * 0.35);
	dirt *= 0.94 + 0.12 * n_fine;
	// Small stones.
	float pebble = smoothstep(0.83, 0.86, n_fine) * smoothstep(0.45, 0.6, n_edge);
	dirt = mix(dirt, dirt_light * 1.25, pebble * 0.5);
	float rim = smoothstep(-2.2, -0.2, d_path) ;
	dirt = mix(dirt, dirt_dark * 0.78, rim * 0.55);
	// Grass creeping into the dirt in clumps, mostly near the edges.
	float creep = smoothstep(0.60, 0.66, n_mid * 0.6 + n_hi * 0.4) * smoothstep(-5.0, -0.5, d_path);
	dirt = mix(dirt, grass * 0.95, creep * 0.8);

	// Yards (build zones): packed ground with their own tint.
	float yard = 1.0 - smoothstep(-0.4, 0.4, d_zone + wobble * 0.6 + ragged);
	vec3 yard_ground = yard_col * (0.90 + 0.14 * n_hi) * (0.95 + 0.10 * n_fine);
	yard_ground = mix(yard_ground, yard_col * 0.80, smoothstep(0.42, 0.34, n_mid) * 0.5);
	yard_ground = mix(yard_ground, grass * 0.95, smoothstep(0.64, 0.70, n_mid * 0.5 + n_hi * 0.5) * 0.7);
	dirt = mix(dirt, yard_ground, yard);

	// Bare patches in the grass next to the path.
	float bare = smoothstep(0.63, 0.70, n_mid * 0.5 + n_edge * 0.5) * (1.0 - smoothstep(0.5, 9.0, d_path));
	grass = mix(grass, dirt_dark * 0.95, bare * 0.55);

	vec3 albedo = mix(grass, dirt, path);
	// A slightly darker fringe where grass meets dirt gives the edge some depth.
	float fringe = smoothstep(0.9, 0.0, abs(d_path + ragged - 0.25));
	albedo *= 1.0 - fringe * 0.16;

	// --- Build grid and footprint preview.
	vec3 emission = vec3(0.0);
	float aa = max(fwidth(p.x), fwidth(p.y));
	if (grid_alpha_0 > 0.001) {
		vec3 g = zone_grid(p, zone0_rect, aa);
		float a = (g.x * 0.55 + g.y * 0.9 + g.z * 0.07) * grid_alpha_0;
		albedo = mix(albedo, grid_color, clamp(a, 0.0, 1.0) * 0.8);
		emission += grid_color * (g.x * 0.25 + g.y * 0.5) * grid_alpha_0;
	}
	if (grid_alpha_1 > 0.001) {
		vec3 g = zone_grid(p, zone1_rect, aa);
		float a = (g.x * 0.55 + g.y * 0.9 + g.z * 0.07) * grid_alpha_1;
		albedo = mix(albedo, grid_color, clamp(a, 0.0, 1.0) * 0.8);
		emission += grid_color * (g.x * 0.25 + g.y * 0.5) * grid_alpha_1;
	}
	if (preview_color.a > 0.001) {
		float d = sd_box(p - preview_rect.xy, preview_rect.zw);
		float fill = 1.0 - smoothstep(-aa, aa, d);
		float edge = 1.0 - smoothstep(0.06, 0.06 + aa * 1.5, abs(d));
		float a = clamp(fill * 0.35 + edge * 0.9, 0.0, 1.0) * preview_color.a;
		albedo = mix(albedo, preview_color.rgb, a);
		emission += preview_color.rgb * a * 0.4;
	}

	ALBEDO = albedo;
	EMISSION = emission;
	ROUGHNESS = 1.0;
	METALLIC = 0.0;
}
