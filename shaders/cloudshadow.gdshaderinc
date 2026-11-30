// Cloud shadows: slow, huge shadows drifting across the land. Each surface projects itself along the sun to a cloud
// deck ~1.8 km up and looks up a noise "cloud" there, so a shadow lies where its (implied) cloud blocks the sun.
// (Idea from Thornwake_Rewrite's Atmosphere.cs, which does it with a decal carrying its real cloud texture.)
// cloud_shadow: xy = drift (noise units), z = strength 0..1, w = scale (1 / metres).
global uniform vec4 cloud_shadow;

float cs_hash(vec2 p) { return fract(sin(dot(p, vec2(41.3, 289.1))) * 15731.743); }
float cs_noise(vec2 p) {
	vec2 i = floor(p), f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	return mix(mix(cs_hash(i), cs_hash(i + vec2(1, 0)), f.x), mix(cs_hash(i + vec2(0, 1)), cs_hash(i + vec2(1, 1)), f.x), f.y);
}
/// 0 = in sunlight, 1 = fully under a cloud.
float cloud_shadow_at(vec3 world_pos, vec3 sun_toward) {
	vec2 p = world_pos.xz + sun_toward.xz / max(sun_toward.y, 0.08) * (1800.0 - world_pos.y);
	p = p * cloud_shadow.w + cloud_shadow.xy;
	float n = cs_noise(p) * 0.6 + cs_noise(p * 2.3 + 7.1) * 0.3 + cs_noise(p * 5.1 + 3.3) * 0.1;
	return smoothstep(0.52, 0.68, n) * cloud_shadow.z;
}
