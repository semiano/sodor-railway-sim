shader_type spatial;
uniform vec3 paint : source_color;
uniform sampler2D grit : repeat_enable, filter_linear_mipmap;
uniform int kind;
uniform vec3 origin;
varying vec3 pos;
varying vec3 axis;

void vertex() {
	pos = (MODEL_MATRIX * vec4(VERTEX, 1.)).xyz + origin;
	axis = normalize(mat3(MODEL_MATRIX) * NORMAL);
	if (kind == 2 || kind == 3) {
		float n = textureLod(grit, VERTEX.xz * .035 + VERTEX.y * .04, 0.).r;
		VERTEX *= .91 + n * .26;
	}
}

void fragment() {
	vec2 plane = abs(axis.y) > .6 ? pos.xz : vec2(abs(axis.x) > .6 ? pos.z : pos.x, pos.y);
	float speck = texture(grit,plane * .148).r - .5;
	float dab = texture(grit,plane * .012).g - .5;
	float wash = texture(grit,plane * .00049).b - .5;
	ALBEDO = paint * (1. + .27 * speck + .17 * dab);
	ROUGHNESS = .79;
	if (kind == 1) { // Scatter and glue
		ALBEDO = mix(vec3(.048,.106,.022),vec3(.201,.329,.073), .5 + wash*.92 + dab*.23);
		ALBEDO *= 1. + speck*.88 + dab*.35;
		ROUGHNESS = .74 + .35*speck;
	} else if (kind == 2) {
		ALBEDO *= 1. + dab*.72 + speck*.62 + axis.y*.28;
		ROUGHNESS = .95;
	} else if (kind == 3) {
		ALBEDO *= .91 + dab*.51 + speck*.33 + wash*.37;
	} else if (kind == 4) {
		ALBEDO *= .94 + speck*1.32 + dab*.38;
	} else if (kind == 5) {
		ALBEDO *= .86 + texture(grit,plane*vec2(.34,.015)).r*.41;
	} else if (kind == 6) {
		bool head = axis.y > .8;
		ALBEDO = head ? vec3(.61,.59,.53) : vec3(.24,.088,.041)*(1.+dab*.5);
		METALLIC = head ? .9 : .35;
		ROUGHNESS = head ? .21 : .68;
	} else if (kind == 7 && abs(axis.y) < .5) {
		vec2 brick = plane / vec2(.39,.168);
		float fade = 1.-smoothstep(.35,1.,fwidth(brick.y));
		brick.x += .5 * mod(floor(brick.y),2.);
		vec2 joint = abs(fract(brick)-.5);
		float mortar = smoothstep(.43,.49,max(joint.x,joint.y));
		float shade = texture(grit,floor(brick)/256.).r;
		ALBEDO = mix(ALBEDO,mix(ALBEDO*(.77+shade*.41),vec3(.49,.36,.25),mortar*.73),fade);
	} else if (kind == 8) {
		float ripple = sin(pos.z*8.+4.*dab+TIME*.38);
		NORMAL = normalize(NORMAL + mat3(VIEW_MATRIX) * vec3(dab*.09,0.,ripple*.092));
		ROUGHNESS = .14;
		METALLIC = .32;
		ALBEDO *= .71 + .17*ripple;
	}
}
