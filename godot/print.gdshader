shader_type canvas_item;
render_mode unshaded;
uniform sampler2D frame : hint_screen_texture, filter_linear, repeat_disable;
uniform bool safe_frame;
uniform float episode_time = -1.;

float hash(vec2 p) {
	vec3 q = fract(vec3(p.xyx) * .1031);
	q += dot(q, q.yzx + 33.33);
	return fract((q.x + q.y) * q.z);
}

void fragment() {
	float tick = floor((episode_time < 0. ? TIME : episode_time) * 25.);
	vec2 weave = vec2(sin(tick * .29), cos(tick * .53)) * .32;
	vec2 uv = SCREEN_UV + weave * SCREEN_PIXEL_SIZE;
	vec2 dx = vec2(SCREEN_PIXEL_SIZE.x, 0.);
	vec2 dy = vec2(0., SCREEN_PIXEL_SIZE.y);
	vec3 c = texture(frame, uv).rgb;
	vec3 halo = (texture(frame, uv+dx).rgb + texture(frame, uv-dx).rgb
		+ texture(frame, uv+dy).rgb + texture(frame, uv-dy).rgb) * .25;
	c = mix(c, halo, .33) + vec3(.04,.014,.005) * max(halo.r - .72, 0.);
	vec2 p = SCREEN_UV * 2. - 1.;
	if (safe_frame) p.x *= max(1., .75 * SCREEN_PIXEL_SIZE.y / SCREEN_PIXEL_SIZE.x);
	float grain = hash(FRAGCOORD.xy + vec2(tick, -tick)) - .5;
	c *= 1. - .155 * smoothstep(.24, 1.9, dot(p,p));
	COLOR = vec4(abs(p.x) > 1. ? vec3(.024) : c + grain * .038, 1.);
}
