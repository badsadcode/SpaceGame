shader_type canvas_item;
// Final pass: palette grade -> gentle static dither -> stationary screen-space paper -> (UI is drawn above this).
// Stage order matches the design doc; nothing here animates, so nothing shimmers.
#include "palette.gdshaderinc"

uniform sampler2D screen_tex : hint_screen_texture, filter_linear_mipmap, repeat_disable;
uniform float grade_amount : hint_range(0.0, 1.0) = 0.85;
uniform float paper_strength : hint_range(0.0, 0.2) = 0.04;
uniform float dither_strength : hint_range(0.0, 0.05) = 0.012;
uniform bool enabled = true;
uniform bool paper_enabled = true;

float hash12(vec2 p) {
	vec3 p3 = fract(vec3(p.xyx) * .1031);
	p3 += dot(p3, p3.yzx + 33.33);
	return fract((p3.x + p3.y) * p3.z);
}
float vnoise(vec2 p) {
	vec2 i = floor(p), f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	return mix(mix(hash12(i), hash12(i + vec2(1, 0)), f.x), mix(hash12(i + vec2(0, 1)), hash12(i + vec2(1, 1)), f.x), f.y);
}
float luma(vec3 c) { return dot(c, vec3(0.299, 0.587, 0.114)); }

// Smooth ramp through the five neutral palette stops (not nearest-colour posterising).
vec3 ramp(float t) {
	t = clamp(t, 0.0, 1.0) * 4.0;
	vec3 a = mix(PAL_CHARCOAL, PAL_PETROL, smoothstep(0.0, 1.0, t));
	vec3 b = mix(a, PAL_SLATE, smoothstep(1.0, 2.0, t));
	vec3 c = mix(b, PAL_FADED, smoothstep(2.0, 3.0, t));
	return mix(c, PAL_PARCH, smoothstep(3.0, 4.0, t));
}

// Static paper: fine irregular fibres + slow density variation. Authored in reference-1080p pixels so grain size is stable.
float paper(vec2 px) {
	float fine = vnoise(px * 0.9) * 0.5 + vnoise(px * 2.1) * 0.25;
	vec2 r = vec2(px.x * 0.8 + px.y * 0.6, -px.x * 0.6 + px.y * 0.8);
	float fibres = vnoise(vec2(r.x * 0.04, r.y * 1.4)) * 0.5 + vnoise(vec2(r.x * 1.6, r.y * 0.05)) * 0.35;
	float density = vnoise(px * 0.012);
	return (fine * 0.5 + fibres * 0.7 + density * 0.6) / 1.8 - 0.5; // centred around 0
}

void fragment() {
	vec4 src = texture(screen_tex, SCREEN_UV);
	vec3 col = src.rgb;
	if (enabled) {
		// Convert to display values (screen texture is linear in Godot 4 canvas shaders).
		vec3 disp = pow(col, vec3(1.0 / 2.2));
		vec3 graded = ramp(luma(disp));
		// keep authored orange accents: weight by how orange the pixel is
		float orangeness = clamp((disp.r - disp.b) * 2.2 - (disp.r - disp.g) * 0.4, 0.0, 1.0);
		orangeness = smoothstep(0.25, 0.6, orangeness);
		vec3 pal_orange = mix(PAL_BURNT, PAL_VIVID, smoothstep(0.45, 0.8, luma(disp)));
		graded = mix(graded, mix(disp, pal_orange, 0.5), orangeness);
		disp = mix(disp, graded, grade_amount);

		// static dither in pixel space (no animation)
		disp += (hash12(floor(FRAGCOORD.xy)) - 0.5) * dither_strength;

		// paper: stationary, screen-space, centred luminance modulation (no hue)
		if (paper_enabled) {
			vec2 px = SCREEN_UV * vec2(1080.0 * (1.0 / SCREEN_PIXEL_SIZE.x) / (1.0 / SCREEN_PIXEL_SIZE.y), 1080.0);
			disp *= 1.0 + paper(px) * paper_strength * 2.0;
		}
		col = pow(clamp(disp, 0.0, 1.0), vec3(2.2));
	}
	COLOR = vec4(col, 1.0);
}
