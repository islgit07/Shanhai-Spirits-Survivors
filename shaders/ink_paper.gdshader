shader_type canvas_item;
// 本命树水墨宣纸：纸纤维噪声 + 泛黄晕染 + 边缘不规则墨渍（边缘透出后面的暗幕）。
uniform vec4 paper_light : source_color = vec4(0.84, 0.77, 0.62, 1.0);
uniform vec4 paper_dark : source_color = vec4(0.58, 0.48, 0.34, 1.0);
uniform vec4 ink_edge : source_color = vec4(0.10, 0.08, 0.06, 1.0);
uniform float margin = 0.035;

float hash(vec2 p) {
	p = fract(p * vec2(123.34, 456.21));
	p += dot(p, p + 45.32);
	return fract(p.x * p.y);
}

float vnoise(vec2 p) {
	vec2 i = floor(p);
	vec2 f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	float a = hash(i);
	float b = hash(i + vec2(1.0, 0.0));
	float c = hash(i + vec2(0.0, 1.0));
	float d = hash(i + vec2(1.0, 1.0));
	return mix(mix(a, b, f.x), mix(c, d, f.x), f.y);
}

float fbm(vec2 p) {
	float v = 0.0;
	float a = 0.5;
	for (int i = 0; i < 5; i++) {
		v += a * vnoise(p);
		p = p * 2.03 + vec2(17.0, 9.0);
		a *= 0.5;
	}
	return v;
}

void fragment() {
	vec2 uv = UV;
	vec2 asp = vec2(16.0, 9.0);
	float cloud = fbm(uv * asp * 0.55);
	float fiber = fbm(uv * asp * vec2(14.0, 3.0));
	float grain = vnoise(uv * asp * 90.0);
	vec3 col = mix(paper_dark.rgb, paper_light.rgb, smoothstep(0.25, 0.8, cloud));
	col *= 0.93 + 0.1 * fiber + 0.04 * grain;

	// 中心亮、四周渐暗泛黄
	vec2 c = uv - 0.5;
	float vig = smoothstep(0.25, 0.78, length(c * vec2(1.0, 0.85)));
	col = mix(col, paper_dark.rgb * 0.62, vig * 0.75);

	// 边缘墨渍：不规则的深色晕染，再向外变透明
	vec2 e = min(uv, 1.0 - uv);
	float edge = min(e.x * 0.9, e.y * 1.6);
	float rag = fbm(uv * asp * 1.6 + 3.0) * 0.06 + fbm(uv * asp * 6.0) * 0.012;
	float d = edge - margin * 0.5 + (rag - 0.04);
	float stain = 1.0 - smoothstep(0.0, 0.07, d);
	col = mix(col, ink_edge.rgb, stain * 0.78);
	float a = smoothstep(-0.005, 0.012, d);
	COLOR = vec4(col, a);
}
