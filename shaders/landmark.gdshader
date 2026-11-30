shader_type spatial;
// For huge human-made landmarks (the ring): lit normally, weathered, and hazed by distance with a warm haze of
// its own, so it sits IN the atmosphere (not pasted on top) but keeps its orange identity, as in the banner.
#include "palette.gdshaderinc"

uniform vec3 base_color : source_color = vec3(0.725, 0.302, 0.125);
uniform float haze_density = 0.00016;   // near the world haze at its distance (sits at its real depth) but a touch clearer
varying vec3 wp;

float hash(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }
float vnoise(vec2 p) {
	vec2 i = floor(p), f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	return mix(mix(hash(i), hash(i + vec2(1, 0)), f.x), mix(hash(i + vec2(0, 1)), hash(i + vec2(1, 1)), f.x), f.y);
}
void vertex() { wp = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz; }
void fragment() {
	// weathering: broad blotches and vertical rain streaks, darker toward burnt, never off-palette
	// (features are tens of metres wide: the ring is seen from kilometres away, finer noise would shimmer)
	float blotch = vnoise(wp.xz * 0.006 + wp.y * 0.004) * 0.6 + vnoise(wp.xy * 0.018) * 0.4;
	float streak = vnoise(vec2(wp.x * 0.035 + wp.z * 0.035, wp.y * 0.003));
	vec3 c = base_color * mix(0.72, 1.04, blotch) * mix(0.85, 1.0, streak);
	ALBEDO = c;
	ROUGHNESS = 1.0;
	SPECULAR = 0.1;

	float d = length(VERTEX);
	float amount = 1.0 - exp(-d * haze_density);
	// haze toward a warm parchment: keeps the orange reading as orange through the grade
	// warm haze (parchment with a little burnt orange) so the ring stays orange through the palette grade
	FOG = vec4(pow(mix(PAL_PARCH, PAL_BURNT, 0.18), vec3(2.2)), amount);
}
