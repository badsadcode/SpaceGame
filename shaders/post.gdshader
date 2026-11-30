shader_type canvas_item;
// Final pass: palette grade -> gentle static dither -> stationary screen-space paper -> (UI is drawn above this).
// Stage order matches the design doc; nothing here animates, so nothing shimmers.
// The screen texture is sampled 1:1 with filter_nearest: asking for mipmaps would make Godot build a mip chain every frame.
#include "palette.gdshaderinc"

uniform sampler2D screen_tex : hint_screen_texture, filter_nearest, repeat_disable;
uniform float grade_amount : hint_range(0.0, 1.0) = 0.55;
uniform float paper_strength : hint_range(0.0, 0.2) = 0.04;
uniform float dither_strength : hint_range(0.0, 0.05) = 0.012;
uniform bool enabled = true;
uniform bool paper_enabled = true;

// Lens flare (kept very restrained: soft glow + two faint ghosts; no streaks, no dirt, no chromatic fringes).
// sun_uv is the sun's screen position, sun_visibility 0..1 (in view, not behind terrain), both set from C#.
uniform vec2 sun_uv = vec2(-10.0);
uniform float sun_visibility = 0.0;
uniform float flare_strength : hint_range(0.0, 2.0) = 1.0;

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
// Stops sit at each swatch's real luminance, so a bright sky actually lands on parchment.
const float L_CHARCOAL = 0.10, L_PETROL = 0.20, L_SLATE = 0.38, L_FADED = 0.56, L_PARCH = 0.80;
vec3 ramp(float l) {
	vec3 c = mix(PAL_CHARCOAL, PAL_PETROL, smoothstep(L_CHARCOAL, L_PETROL, l));
	c = mix(c, PAL_SLATE, smoothstep(L_PETROL, L_SLATE, l));
	c = mix(c, PAL_FADED, smoothstep(L_SLATE, L_FADED, l));
	return mix(c, PAL_PARCH, smoothstep(L_FADED, L_PARCH, l));
}

// Static paper: fine irregular fibres + slow density variation. Authored in reference-1080p pixels so grain size is stable.
float paper(vec2 px) {
	// Warp the lookup so the fibre directions wander instead of forming a regular weave.
	px += 9.0 * vec2(vnoise(px * 0.015), vnoise(px * 0.015 + 17.0));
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
		// Canvas shaders already work in display (sRGB) values, so no gamma conversion here.
		vec3 disp = col;
		vec3 graded = ramp(luma(disp));
		// keep authored orange accents: weight by how orange the pixel is
		// Orange = strongly red-over-blue AND clearly less green than red. Parchment (sky, light) fails the second test.
		float gr = disp.g / max(disp.r, 0.001);
		float orangeness = smoothstep(0.30, 0.50, disp.r - disp.b) * smoothstep(0.80, 0.62, gr);
		vec3 pal_orange = mix(PAL_BURNT, PAL_VIVID, smoothstep(0.45, 0.8, luma(disp)));
		graded = mix(graded, mix(disp, pal_orange, 0.5), orangeness);
		disp = mix(disp, graded, grade_amount);

		// lens flare: added in display space after the grade, in palette colours
		if (sun_visibility > 0.001 && flare_strength > 0.0) {
			float aspect = (1.0 / SCREEN_PIXEL_SIZE.x) / (1.0 / SCREEN_PIXEL_SIZE.y);
			vec2 a = vec2(aspect, 1.0);
			float k = sun_visibility * flare_strength;
			float dsun = length((SCREEN_UV - sun_uv) * a);
			disp += PAL_PARCH * (exp(-dsun * 9.0) * 0.22 + exp(-dsun * 2.2) * 0.05) * k;   // veiling glow
			vec2 axis = vec2(0.5) - sun_uv;                                                // ghosts sit on the line through the centre
			float g1 = length((SCREEN_UV - (sun_uv + axis * 1.35)) * a);
			float g2 = length((SCREEN_UV - (sun_uv + axis * 1.9)) * a);
			disp += mix(PAL_PARCH, PAL_VIVID, 0.35) * smoothstep(0.055, 0.035, g1) * 0.035 * k;
			disp += PAL_FADED * smoothstep(0.11, 0.07, g2) * 0.025 * k;
		}

		// static dither in pixel space (no animation)
		disp += (hash12(floor(FRAGCOORD.xy)) - 0.5) * dither_strength;

		// paper: stationary, screen-space, centred luminance modulation (no hue)
		if (paper_enabled) {
			vec2 px = SCREEN_UV * vec2(1080.0 * (1.0 / SCREEN_PIXEL_SIZE.x) / (1.0 / SCREEN_PIXEL_SIZE.y), 1080.0);
			disp *= 1.0 + paper(px) * paper_strength * 2.0;
		}
		col = clamp(disp, 0.0, 1.0);
	}
	COLOR = vec4(col, 1.0);
}
