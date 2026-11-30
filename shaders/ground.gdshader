shader_type spatial;
// Matte dust and stone, authored in the palette and lit by the real directional light.
// Sun-facing slopes lean toward parchment, steep faces go dark and rocky, wind ripples run across the flats.
#include "palette.gdshaderinc"
#include "cloudshadow.gdshaderinc"

global uniform vec3 sun_dir;   // direction TOWARD the sun (world space)
global uniform vec3 wind;      // xz = unit wind direction, y = strength 0..1
global uniform sampler2D trail_tex;  // footprint depth 0..1 around the player (see Dust.cs)
global uniform vec4 trail_rect;      // xy = world min corner, z = size in metres, w = 1/size

varying vec3 wp;
varying float vdist;
float hash(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }
float vnoise(vec2 p) {
	vec2 i = floor(p), f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	return mix(mix(hash(i), hash(i + vec2(1, 0)), f.x), mix(hash(i + vec2(0, 1)), hash(i + vec2(1, 1)), f.x), f.y);
}
// Far mesh only: vertices strictly inside the near patch drop far below it, so the detailed patch shows there.
uniform vec2 hole_centre = vec2(0.0);
uniform float hole_half = 0.0;

void vertex() {
	wp = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	if (hole_half > 0.0 && all(lessThan(abs(wp.xz - hole_centre), vec2(hole_half)))) {
		VERTEX.y -= 300.0;
		wp.y -= 300.0;
	}
	vdist = length((MODELVIEW_MATRIX * vec4(VERTEX, 1.0)).xyz);
}

void fragment() {
	vec3 wn = normalize((INV_VIEW_MATRIX * vec4(NORMAL, 0.0)).xyz);
	float detail = 1.0 - smoothstep(40.0, 260.0, vdist); // fine noise fades with distance so far terrain stays calm
	float n = vnoise(wp.xz * 0.05) * 0.8 + vnoise(wp.xz * 0.4) * 0.15 * detail + vnoise(wp.xz * 3.0) * 0.05 * detail;

	// Wind ripples: long crests across the wind direction, broken up by noise, only on gentle slopes.
	vec2 wd = normalize(wind.xz + vec2(0.0001));
	float along = dot(wp.xz, wd);
	float ph = along * 2.2 + vnoise(wp.xz * 0.35) * 7.0;
	float flatness = smoothstep(0.75, 0.95, wn.y) * (1.0 - smoothstep(60.0, 300.0, vdist));
	float amp = 0.22 * flatness * (0.4 + 0.6 * vnoise(wp.xz * 0.08));
	vec3 grad = vec3(wd.x, 0.0, wd.y) * cos(ph) * 2.2 * amp;
	vec3 pn = normalize(wn - grad);

	// Footprints: depth from the trail map; its gradient tilts the normal like a shallow dent with soft walls.
	vec2 tuv = (wp.xz - trail_rect.xy) * trail_rect.w;
	float print_depth = 0.0;
	if (all(greaterThan(tuv, vec2(0.0))) && all(lessThan(tuv, vec2(1.0)))) {
		float px = 1.0 / 512.0;
		print_depth = texture(trail_tex, tuv).r;
		float dx = texture(trail_tex, tuv + vec2(px, 0.0)).r - texture(trail_tex, tuv - vec2(px, 0.0)).r;
		float dz = texture(trail_tex, tuv + vec2(0.0, px)).r - texture(trail_tex, tuv - vec2(0.0, px)).r;
		pn = normalize(pn + vec3(dx, 0.0, dz) * 0.6);   // gentle: a stronger tilt read as bright blobs
	}
	NORMAL = normalize((VIEW_MATRIX * vec4(pn, 0.0)).xyz);

	// base: charcoal troughs to slate highs; faint strata by height
	vec3 c = mix(mix(PAL_CHARCOAL, PAL_PETROL, 0.6), PAL_SLATE, smoothstep(0.2, 0.8, n) * 0.85);
	float strata = smoothstep(0.4, 0.6, sin(wp.y * 0.35 + n * 5.0) * 0.5 + 0.5);
	c = mix(c, PAL_FADED, strata * 0.12);

	// sun-facing surfaces lean parchment, steep faces turn dark rock
	float facing = clamp(dot(pn, normalize(sun_dir)), 0.0, 1.0);
	c = mix(c, PAL_PARCH * 0.85, smoothstep(0.35, 0.95, facing) * 0.55);
	float steep = smoothstep(0.55, 0.3, wn.y);
	c = mix(c, PAL_PETROL, steep * 0.7);

	// pressed dust is darker and smoother
	c *= 1.0 - print_depth * 0.18;

	// Drifting dust streaks: faint pale bands sliding downwind, only near the player and only in gusts.
	vec2 q = vec2(dot(wp.xz, wd), dot(wp.xz, vec2(-wd.y, wd.x)));
	float streak = vnoise(vec2(q.x * 0.35 - TIME * 3.0, q.y * 2.6)) * vnoise(vec2(q.x * 0.07 - TIME * 0.9, q.y * 0.45));
	float gust = smoothstep(0.35, 1.0, wind.y);
	c = mix(c, PAL_FADED, smoothstep(0.3, 0.7, streak) * gust * 0.4 * flatness);

	c *= 1.0 - cloud_shadow_at(wp, normalize(sun_dir)) * 0.45;
	ALBEDO = pow(c, vec3(2.2));
	ROUGHNESS = 1.0;
	SPECULAR = 0.0;
}
