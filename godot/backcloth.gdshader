shader_type sky;

float noise(vec2 p) {
	vec2 i = floor(p), f = smoothstep(vec2(0.),vec2(1.),fract(p));
	vec4 v = fract(sin(dot(i,vec2(11.7,43.1)) + vec4(0.,11.7,43.1,54.8))*1357.);
	return mix(mix(v.x,v.y,f.x),mix(v.z,v.w,f.x),f.y);
}

void sky() {
	vec3 d = EYEDIR;
	float h = d.y;
	vec2 p = d.xz * 3. / max(.12,h+.18);
	float cloud = noise(p)*.55 + noise(p*2.5)*.29 + noise(p*5.7)*.12 + noise(p*13.)*.04;
	vec3 blue = mix(vec3(.63,.72,.78),vec3(.072,.318,.69),smoothstep(.01,.26,h));
	COLOR = mix(blue,vec3(1.,.965,.89),.86*smoothstep(.48,.72,cloud)*smoothstep(.04,.14,h));
	float hills = .028 + .07*noise(d.xz*6.) + .02*noise(d.xz*21.);
	COLOR = mix(COLOR,vec3(.379,.521,.504),1.-smoothstep(hills-.008,hills+.008,h));
	float ridge = .023 + .046*noise(d.zx*8.) + .009*noise(d.zx*35.);
	COLOR = mix(COLOR,vec3(.235,.353,.205),1.-smoothstep(ridge-.004,ridge+.004,h));
}
