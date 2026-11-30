// Shared body of rock.gdshader and rock_hazed.gdshader (see those for what differs).
// Rocks (Tom's kit): palette colours, baked cavity from vertex colour, optional strata, dust settling on top faces
// so they sit IN the ground, and the same sun-facing parchment lean as the terrain.
#include "palette.gdshaderinc"
#include "cloudshadow.gdshaderinc"

global uniform vec3 sun_dir;

uniform vec3 dark : source_color = vec3(0.078, 0.106, 0.129);
uniform vec3 light : source_color = vec3(0.322, 0.400, 0.427);
uniform float strata = 0.0;        // 0..1, layered sandstone uses it
uniform float strata_scale = 3.0;  // bands per metre (world space, so scaled rocks keep sensible layers)
uniform float underside_bounce = 0.0;  // floating rocks: warm light reflected up from the sunlit dust below
#ifdef ROCK_CUSTOM_HAZE
uniform float haze_density = 0.00016;
#endif

varying vec3 wp;
varying vec3 wn;
varying float vdist;

float hash(vec3 p) { return fract(sin(dot(p, vec3(127.1, 311.7, 74.7))) * 43758.5453); }
float vnoise(vec3 p) {
	vec3 i = floor(p), f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	return mix(mix(mix(hash(i), hash(i + vec3(1, 0, 0)), f.x), mix(hash(i + vec3(0, 1, 0)), hash(i + vec3(1, 1, 0)), f.x), f.y),
	           mix(mix(hash(i + vec3(0, 0, 1)), hash(i + vec3(1, 0, 1)), f.x), mix(hash(i + vec3(0, 1, 1)), hash(i + vec3(1, 1, 1)), f.x), f.y), f.z);
}

void vertex() {
	wp = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	wn = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
	vdist = length((MODELVIEW_MATRIX * vec4(VERTEX, 1.0)).xyz);
}

void fragment() {
	float detail = 1.0 - smoothstep(30.0, 150.0, vdist);
	float n = vnoise(wp * 0.6) * 0.65 + vnoise(wp * 2.7) * 0.35 * detail;
	vec3 c = mix(dark, light, n);

	// layered sandstone: soft world-space bands, wobbling a little
	float band = sin(wp.y * strata_scale * 6.2832 + vnoise(wp * 0.8) * 2.5) * 0.5 + 0.5;
	c = mix(c, mix(dark, PAL_FADED, 0.6), smoothstep(0.55, 0.9, band) * strata * 0.45);

	// baked cavity/AO from the kit's vertex colours
	float cavity = clamp(dot(COLOR.rgb, vec3(0.333)) * 1.6, 0.35, 1.0);
	c *= cavity;

	vec3 n_w = normalize(wn);
	// dust settled on upward faces, in the terrain's dust tone
	float dusty = smoothstep(0.55, 0.9, n_w.y);
	c = mix(c, mix(mix(PAL_CHARCOAL, PAL_PETROL, 0.6), PAL_SLATE, 0.55), dusty * 0.6);
	// sunward faces lean warm, like the ground
	float facing = clamp(dot(n_w, normalize(sun_dir)), 0.0, 1.0);
	c = mix(c, PAL_PARCH * 0.8, smoothstep(0.4, 0.95, facing) * 0.4);

	c *= 1.0 - cloud_shadow_at(wp, normalize(sun_dir)) * 0.45;
	ALBEDO = pow(c, vec3(2.2));
	ROUGHNESS = 1.0;
	SPECULAR = 0.15;
	// Undersides of floating rocks face only the ground; real stone there catches light bounced off the dust.
	// (SSIL can't supply it: the lit ground under a rock is usually off screen.)
	float down = smoothstep(0.0, -0.8, n_w.y);
	EMISSION = pow(mix(PAL_SLATE, PAL_PARCH, 0.3), vec3(2.2)) * down * underside_bounce * 0.35;
#ifdef ROCK_CUSTOM_HAZE
	// far landmarks (the floating island): the same warm, lighter haze as the ring, so both sit at one depth
	FOG = vec4(pow(mix(PAL_PARCH, PAL_FADED, 0.35), vec3(2.2)), 1.0 - exp(-length(VERTEX) * haze_density));
#endif
}
