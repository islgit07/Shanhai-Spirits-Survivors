shader_type canvas_item;

// 全屏水墨转场。progress 由 InkTransition.cs 从 0 推到 1，墨迹由噪声、径向晕染
// 和横向笔锋叠出。style 0 是中心爆墨，1 是横向扫墨，2 是双侧合墨，3 是斜向行笔。
uniform float progress : hint_range(0.0, 1.0) = 0.0;
uniform float seed = 0.0;
uniform float style = 0.0;
uniform vec4 ink_color : source_color = vec4(0.025, 0.025, 0.024, 0.98);
uniform vec4 paper_color : source_color = vec4(0.985, 0.985, 0.975, 1.0);

float hash21(vec2 p) {
	p = fract(p * vec2(233.34, 851.73));
	p += dot(p, p + 23.45);
	return fract(p.x * p.y);
}

float noise(vec2 p) {
	vec2 i = floor(p);
	vec2 f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	return mix(mix(hash21(i), hash21(i + vec2(1.0, 0.0)), f.x),
		mix(hash21(i + vec2(0.0, 1.0)), hash21(i + vec2(1.0, 1.0)), f.x), f.y);
}

float fbm(vec2 p) {
	float v = 0.0;
	float a = 0.5;
	for (int i = 0; i < 5; i++) {
		v += noise(p) * a;
		p = p * 2.03 + vec2(17.1, 9.7);
		a *= 0.5;
	}
	return v;
}

void fragment() {
	vec2 uv = UV;
	vec2 centered = uv - vec2(0.5);
	float aspect = SCREEN_PIXEL_SIZE.y / max(SCREEN_PIXEL_SIZE.x, 0.0001);
	vec2 aspect_centered = centered * vec2(1.0, aspect);
	float radial = length(aspect_centered);
	float horizontal = abs(centered.y) * 1.55 + abs(centered.x) * 0.10;
	float diagonal = abs(centered.x * 0.85 + centered.y * 0.22);
	float shape = radial;
	if (style > 0.5 && style < 1.5) {
		shape = horizontal;
	} else if (style >= 1.5) {
		if (style < 2.5) {
			shape = min(length((uv - vec2(0.18, 0.5)) * vec2(0.95, aspect)),
				length((uv - vec2(0.82, 0.5)) * vec2(0.95, aspect)));
			shape = shape * 0.82 + diagonal * 0.18;
		} else {
			shape = uv.x * 0.78 + uv.y * 0.22;
			shape += (fbm(uv * vec2(7.0, 2.2) + seed * 2.0) - 0.5) * 0.22;
		}
	}

	float broad = fbm(uv * vec2(4.6, 3.9) + seed * 3.1);
	float brush = fbm(vec2(uv.x * 18.0 + seed * 1.7, uv.y * 3.4 - seed));
	float grain = noise(uv * 75.0 + seed * 11.0);
	float ink_shape = shape + (broad - 0.5) * 0.28 + (brush - 0.5) * 0.16;
	float threshold = mix(0.02, 1.03, progress);
	float ink = 1.0 - smoothstep(threshold - 0.055, threshold + 0.045, ink_shape);

	// 细笔锋和飞溅点让边缘保持素材中的干湿笔触。
	float bristle = smoothstep(0.22, 0.78, brush) * smoothstep(0.96, 0.60, abs(ink_shape - threshold) * 8.0);
	float splatter = smoothstep(0.82, 0.98, grain) * smoothstep(0.60, 0.15, abs(ink_shape - threshold) * 14.0);
	float alpha = clamp(ink + bristle * 0.18 + splatter * 0.16, 0.0, 0.98);
	vec3 col = mix(paper_color.rgb, ink_color.rgb, clamp(alpha * 1.08, 0.0, 1.0));
	COLOR = vec4(col, alpha);
}
