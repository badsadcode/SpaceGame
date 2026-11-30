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
	float n = vnoise(wp.xz * 0.12) * 0.6 + vnoise(wp.xz * 0.9) * 0.3 + vnoise(wp.xz * 5.0) * 0.1;
	float strata = smoothstep(0.35, 0.65, sin(wp.x * 0.05 + n * 6.0) * 0.5 + 0.5);
	vec3 c = mix(PAL_CHARCOAL, PAL_PETROL, smoothstep(0.25, 0.75, n));
	c = mix(c, PAL_SLATE, strata * 0.25);
	ALBEDO = pow(c, vec3(2.2));
	ROUGHNESS = 1.0;
	SPECULAR = 0.0;
}
