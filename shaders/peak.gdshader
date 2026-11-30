shader_type spatial;
// Basin crags built from Tom's "Snowy peaks" (scaled ~18-40x). Rock and snow surfaces use this shader with different
// base colours. They write their own, lighter haze (FOG output) so they keep their shape at 1-2 km.
#include "palette.gdshaderinc"
#include "cloudshadow.gdshaderinc"

global uniform vec3 sun_dir;

uniform vec3 base_color : source_color = vec3(0.32, 0.40, 0.43);
uniform float haze_density = 0.00012;

varying vec3 wp;
varying vec3 wn;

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
}

void fragment() {
	// mountain-scale variation only (tens to hundreds of metres)
	float n = vnoise(wp * 0.004) * 0.6 + vnoise(wp * 0.018) * 0.4;
	vec3 c = base_color * mix(0.8, 1.08, n);
	float facing = clamp(dot(normalize(wn), normalize(sun_dir)), 0.0, 1.0);
	c = mix(c, PAL_PARCH * 0.9, smoothstep(0.3, 0.95, facing) * 0.35);
	c *= 1.0 - cloud_shadow_at(wp, normalize(sun_dir)) * 0.4;
	ALBEDO = pow(c, vec3(2.2));
	ROUGHNESS = 1.0;
	SPECULAR = 0.0;

	float amount = 1.0 - exp(-length(VERTEX) * haze_density);
	FOG = vec4(pow(mix(PAL_FADED, PAL_PARCH, 0.45), vec3(2.2)), amount);
}
