// The ground part of a Last Resort strike: one flat quad over the circle that shows, by its
// "age" (0 at the strike, 1 when the effect ends), a bright fill, a shock wave running out to
// the rim, the rim itself and a glow that dies away. Alpha blended and never brighter than its
// colours, so it keeps its hue under the glow post effect. Driven by fx/StrikeGround.cs.
shader_type spatial;
render_mode unshaded, blend_mix, cull_disabled, depth_draw_never, shadows_disabled;

uniform float age = 0.0;
uniform vec4 hot : source_color = vec4(1.0, 0.93, 0.7, 1.0);
uniform vec4 mid : source_color = vec4(1.0, 0.5, 0.12, 1.0);
uniform vec4 cool : source_color = vec4(0.75, 0.12, 0.05, 1.0);
// The circle's radius as a share of half the quad (the quad is a little larger than the circle).
uniform float circle = 0.95;

float hash(vec2 p) {
	return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453);
}

void fragment() {
	vec2 uv = (UV - 0.5) * 2.0 / circle;
	float d = length(uv);
	float inside = smoothstep(1.0, 0.95, d);
	// Broken up a little so that it is not a clean disc of one colour.
	vec2 cell = floor(uv * 9.0);
	float rough = 0.75 + 0.25 * hash(cell);

	float flash = inside * (1.0 - smoothstep(0.0, 0.3, age));
	float front = min(age * 4.0, 1.0);
	float wave = smoothstep(0.16, 0.0, abs(d - front)) * (1.0 - smoothstep(0.25, 0.6, age));
	float rim = smoothstep(0.05, 0.0, abs(d - 0.97)) * (1.0 - smoothstep(0.45, 1.0, age));
	float glow = inside * (0.3 + 0.35 * d) * rough * (1.0 - smoothstep(0.15, 1.0, age));

	float heat = clamp(flash + wave, 0.0, 1.0);
	vec3 c = mix(mid.rgb, hot.rgb, heat);
	c = mix(cool.rgb, c, clamp(heat + rim + (1.0 - age) * 0.7, 0.0, 1.0));
	ALBEDO = c;
	ALPHA = clamp(flash * 0.8 + wave * 0.9 + rim * 0.9 + glow * 0.6, 0.0, 0.95);
}
