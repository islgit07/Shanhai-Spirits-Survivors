shader_type canvas_item;
// 全屏水墨滤镜：去饱和 → 墨色/宣纸色渐变映射 → 柔和色阶（墨分五彩）→ 描边 → 纸纹 → 墨晕暗角。
// 强度可由 InkFilter.cs 统一调（ink_strength = 0 即关闭）。
uniform sampler2D screen_tex : hint_screen_texture, filter_linear, repeat_disable;
uniform sampler2D paper_tex : filter_linear, repeat_enable;
uniform float ink_strength : hint_range(0.0, 1.0) = 0.14;
uniform vec4 ink_dark : source_color = vec4(0.055, 0.055, 0.055, 1.0);
uniform vec4 paper_lit : source_color = vec4(0.98, 0.98, 0.96, 1.0);

float hash21(vec2 p) {
	p = fract(p * vec2(233.34, 851.73));
	p += dot(p, p + 23.45);
	return fract(p.x * p.y);
}

float vnoise(vec2 p) {
	vec2 i = floor(p);
	vec2 f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	return mix(mix(hash21(i), hash21(i + vec2(1, 0)), f.x),
			mix(hash21(i + vec2(0, 1)), hash21(i + vec2(1, 1)), f.x), f.y);
}

float luma(vec3 c) {
	return dot(c, vec3(0.299, 0.587, 0.114));
}

void fragment() {
	vec2 px = SCREEN_PIXEL_SIZE;
	vec3 src = texture(screen_tex, SCREEN_UV).rgb;
	float l = luma(src);

	// 1 去饱和，保留一点色相（朱砂 / 青碧仍可辨）
	vec3 desat = mix(src, vec3(l), 0.62);

	// 2 色阶：把明度切成 6 档再柔和混回去，像层层淡墨
	float steps = 6.0;
	float post = floor(l * steps + 0.5) / steps;
	float lw = mix(l, post, 0.35);

	// 3 渐变映射：暗部 = 焦墨，亮部 = 宣纸；整体提亮一点避免夜景一团黑
	float lm = pow(clamp(lw, 0.0, 1.0), 0.78);
	vec3 gm = mix(ink_dark.rgb, paper_lit.rgb, smoothstep(0.02, 0.9, lm));
	vec3 col = mix(desat, gm, 0.5);

	// 4 描边：四邻域亮度差，压暗轮廓（很轻，避免文字发糊）
	float lu = luma(texture(screen_tex, SCREEN_UV + vec2(0.0, -px.y)).rgb);
	float ld = luma(texture(screen_tex, SCREEN_UV + vec2(0.0, px.y)).rgb);
	float ll = luma(texture(screen_tex, SCREEN_UV + vec2(-px.x, 0.0)).rgb);
	float lr = luma(texture(screen_tex, SCREEN_UV + vec2(px.x, 0.0)).rgb);
	float edge = clamp(length(vec2(lr - ll, ld - lu)) * 2.2, 0.0, 1.0);
	col *= 1.0 - edge * 0.28;

	// 5 纸纹：低频宣纸云纹 + 高频纤维
	vec2 sp = SCREEN_UV / (px * 1.0);
	float cloud = vnoise(sp / 220.0) * 0.6 + vnoise(sp / 60.0) * 0.4;
	float fiber = vnoise(sp * vec2(0.9, 0.18));
	vec3 paper_sample = texture(paper_tex, fract(SCREEN_UV * vec2(1.35, 1.20))).rgb;
	float paper_value = luma(paper_sample);
	col *= 0.90 + 0.10 * cloud;
	col *= 0.97 + 0.03 * fiber;
	col *= 0.94 + paper_value * 0.08;
	// 暖黄纸色罩染
	col = mix(col, col * vec3(1.01, 1.01, 1.00), 0.5);

	// 6 墨晕暗角：边缘不规则变暗
	vec2 c = SCREEN_UV - 0.5;
	float r = length(c * vec2(1.0, 0.9));
	float wob = vnoise(sp / 90.0 + 7.0) * 0.08;
	float vig = smoothstep(0.42 + wob, 0.82, r);
	col = mix(col, ink_dark.rgb, vig * 0.28);

	COLOR = vec4(mix(src, col, ink_strength), 1.0);
}
