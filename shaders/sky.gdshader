shader_type sky;
// Parchment sky with slow cloud bands and one immense neighbouring planet.
// Colours here are in linear space inside the sky shader, so convert the sRGB palette first.
#include "palette.gdshaderinc"

uniform vec3 planet_dir = vec3(-0.50, 0.30, -0.81);
uniform float planet_radius : hint_range(0.05, 0.8) = 0.23;
uniform vec3 sun_dir = vec3(0.55, 0.22, -0.8);
// Advanced from C# a few times a second. Deliberately not the built-in time: a sky shader that reads it makes
// Godot re-render the radiance cubemap (our ambient light source) every frame.
uniform float cloud_drift = 0.0;

float hash(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }
float vnoise(vec2 p) {
	vec2 i = floor(p), f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	return mix(mix(hash(i), hash(i + vec2(1, 0)), f.x), mix(hash(i + vec2(0, 1)), hash(i + vec2(1, 1)), f.x), f.y);
}
vec3 lin(vec3 c) { return pow(c, vec3(2.2)); }

void sky() {
	vec3 d = normalize(EYEDIR);
	float h = d.y;

	// base: faded haze at the horizon, parchment glow above, petrol toward the zenith
	vec3 col = mix(lin(PAL_FADED), lin(PAL_PARCH), smoothstep(-0.02, 0.28, h));
	col = mix(col, lin(PAL_SLATE), smoothstep(0.55, 1.0, h) * 0.85);

	// long, slow cloud bands
	float band = vnoise(vec2(d.x / max(h + 0.25, 0.1) * 0.7 + cloud_drift, h * 9.0));
	float bands = smoothstep(0.55, 0.85, band) * smoothstep(0.02, 0.22, h) * (1.0 - smoothstep(0.35, 0.7, h));
	col = mix(col, mix(lin(PAL_FADED), lin(PAL_PARCH), 0.45), bands * 0.5);

	// the sun: a small bright (HDR) disc and a soft halo. The disc is what the sun shafts gather and glow picks up;
	// the tonemapper and the palette grade bring it back into parchment.
	float sd = max(dot(d, normalize(sun_dir)), 0.0);
	col += lin(PAL_PARCH) * pow(sd, 90.0) * 0.35;
	col += lin(PAL_PARCH) * smoothstep(0.99985, 0.99993, sd) * 9.0;   // disc, ~0.9 degrees across
	col += lin(PAL_PARCH) * pow(sd, 1400.0) * 1.6;                    // tight halo

	// the neighbouring planet: banded disc, lit from the sun side, swallowed at the limb
	vec3 pdir = normalize(planet_dir);
	float ang = acos(clamp(dot(d, pdir), -1.0, 1.0));
	if (ang < planet_radius) {
		float r = ang / planet_radius;
		vec3 up = normalize(cross(pdir, vec3(0, 1, 0)));
		vec3 vv = cross(up, pdir);
		vec2 q = vec2(dot(d - pdir, up), dot(d - pdir, vv)) / planet_radius;
		float z = sqrt(max(1.0 - dot(q, q), 0.0));
		vec3 nrm = normalize(up * q.x + vv * q.y - pdir * z);   // surface normal facing the viewer

		float stripes = vnoise(vec2(q.y * 9.0 + vnoise(q * 3.0) * 1.6, 0.5));
		vec3 pc = mix(lin(PAL_SLATE), lin(PAL_FADED), stripes);

		// lit by the same sun as the world: soft terminator, faint reflected glow on the night side
		float ndl = dot(nrm, normalize(sun_dir));
		float lit = smoothstep(-0.15, 0.45, ndl);
		vec3 day = mix(pc, lin(PAL_PARCH), 0.30 * smoothstep(0.3, 1.0, ndl));
		vec3 night = lin(PAL_PETROL) * 0.9;
		pc = mix(night, day, lit);
		// thin atmosphere rim on the sunward limb
		pc += lin(PAL_PARCH) * 0.35 * pow(1.0 - z, 3.0) * smoothstep(0.0, 0.6, ndl);
		float edge = smoothstep(1.0, 0.992, r);
		col = mix(col, pc, edge);
	}
	// atmospheric halo around it
	col = mix(col, lin(PAL_PARCH), smoothstep(planet_radius * 1.5, planet_radius, ang) * 0.12);

	// hide everything below the horizon with ground haze so no seam shows
	col = mix(col, lin(PAL_SLATE), smoothstep(0.0, -0.05, h));
	COLOR = col;
}
