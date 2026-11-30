shader_type spatial;
// Matte charcoal/petrol dust with soft strata. Authored in the palette; lit by the real directional light.
#include "palette.gdshaderinc"

varying vec3 wp;
float hash(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }
float vnoise(vec2 p) {
	vec2 i = floor(p), f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	return mix(mix(hash(i), hash(i + vec2(1, 0)), f.x), mix(hash(i + vec2(0, 1)), hash(i + vec2(1, 1)), f.x), f.y);
}
void vertex() { wp = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz; }
void fragment() {
	float n = vnoise(wp.xz * 0.05) * 0.8 + vnoise(wp.xz * 0.4) * 0.15 + vnoise(wp.xz * 3.0) * 0.05;
	float strata = smoothstep(0.4, 0.6, sin(wp.y * 1.6 + n * 5.0) * 0.5 + 0.5);
	vec3 c = mix(PAL_CHARCOAL, PAL_SLATE, smoothstep(0.2, 0.8, n) * 0.85);
	c = mix(c, PAL_FADED, strata * 0.12);
	ALBEDO = pow(c, vec3(2.2));
	ROUGHNESS = 1.0;
	SPECULAR = 0.0;
}
