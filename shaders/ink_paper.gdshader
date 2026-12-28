shader_type canvas_item;
// 本命树极简亮白水墨宣纸：清透白宣 + 极浅水墨云纹 + 柔和墨韵毛边（明亮通透不压抑）。
uniform vec4 paper_light : source_color = vec4(0.99, 0.99, 0.98, 1.0);
uniform vec4 paper_dark : source_color = vec4(0.92, 0.92, 0.90, 1.0);
uniform vec4 ink_edge : source_color = vec4(0.32, 0.32, 0.30, 1.0);
uniform float margin = 0.032;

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
	vec3 col = mix(paper_dark.rgb, paper_light.rgb, smoothstep(0.18, 0.82, cloud));
	col *= 0.975 + 0.03 * fiber;

	// 极轻柔的边缘淡墨过渡，保持整体洁白明亮
	vec2 c = uv - 0.5;
	float vig = smoothstep(0.40, 0.88, length(c * vec2(1.0, 0.85)));
	col = mix(col, paper_dark.rgb * 0.94, vig * 0.45);

	vec2 e = min(uv, 1.0 - uv);
	float edge = min(e.x * 0.9, e.y * 1.6);
	float rag = fbm(uv * asp * 1.6 + 3.0) * 0.05 + fbm(uv * asp * 6.0) * 0.01;
	float d = edge - margin * 0.5 + (rag - 0.032);
	float stain = 1.0 - smoothstep(0.0, 0.045, d);
	col = mix(col, ink_edge.rgb, stain * 0.35);
	float a = smoothstep(-0.005, 0.012, d);
	COLOR = vec4(col, a);
}
