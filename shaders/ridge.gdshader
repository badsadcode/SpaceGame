shader_type spatial;
render_mode unshaded, cull_disabled, fog_disabled;
// One flat silhouette layer of distant mountains. Stack several at increasing distance for atmospheric depth.
uniform vec3 layer_color : source_color = vec3(0.32, 0.40, 0.43);
uniform float base_height = 20.0;
uniform float amplitude = 40.0;
uniform float frequency = 0.012;
uniform float seed = 0.0;
varying vec3 wp;
float hash(float n) { return fract(sin(n) * 43758.5453); }
float vnoise(float x) { float i = floor(x), f = fract(x); f = f * f * (3.0 - 2.0 * f); return mix(hash(i), hash(i + 1.0), f); }
void vertex() { wp = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz; }
void fragment() {
	float x = wp.x * frequency + seed;
	float ridge = base_height + amplitude * (vnoise(x) * 0.6 + vnoise(x * 2.3) * 0.28 + vnoise(x * 6.1) * 0.12);
	if (wp.y > ridge) discard;
	ALBEDO = layer_color;
}
