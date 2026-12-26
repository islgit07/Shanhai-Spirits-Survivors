shader_type canvas_item;
// 俯视世界水墨宣纸地面（世界 UV 空间，随镜头自然平移，零逐帧 CPU 开销）：
// 宣纸帘纹纤维 + 茶褐古旧晕染 + 泼墨地貌浅云 + 披麻皴山脉等高暗纹 + 卷轴焦墨毛边。
uniform float world_seed = 1.0;
uniform sampler2D paper_tex : filter_linear, repeat_enable;

float hash21(vec2 p) {
	p = fract(p * vec2(127.1, 311.7) + world_seed * 0.013);
	p += dot(p, p + 34.23);
	return fract(p.x * p.y);
}

float vnoise(vec2 p) {
	vec2 i = floor(p);
	vec2 f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	float a = hash21(i);
	float b = hash21(i + vec2(1.0, 0.0));
	float c = hash21(i + vec2(0.0, 1.0));
	float d = hash21(i + vec2(1.0, 1.0));
	return mix(mix(a, b, f.x), mix(c, d, f.x), f.y);
}

float fbm(vec2 p) {
	float v = 0.0;
	float a = 0.5;
	mat2 rot = mat2(vec2(0.80, 0.60), vec2(-0.60, 0.80));
	for (int i = 0; i < 5; i++) {
		v += a * vnoise(p);
		p = rot * p * 2.04 + vec2(13.7, 7.3);
		a *= 0.5;
	}
	return v;
}

void fragment() {
	// COLOR 在此处携带 PlaneField.Modulate（昼夜） * _ground.Modulate（PlaneGroundTint）
	vec4 mod_col = COLOR;
	vec2 uv = UV;
	// 56x56 世界尺度坐标
	vec2 wp = (uv - 0.5) * 56.0;

	// 1. 宣纸基底：大尺度古旧茶渍晕染 + 纸浆云纹 + 竹帘横纹纤维
	float age_cloud = fbm(wp * 0.09);
	float pulp = fbm(wp * 0.45 + 11.0);
	float bamboo_laid = sin(wp.y * 26.0 + vnoise(wp * 2.5) * 2.2) * 0.5 + 0.5;
	float fine_grain = vnoise(wp * 7.5);
	vec3 paper_sample = texture(paper_tex, fract(uv * vec2(1.9, 1.6))).rgb;
	float paper_value = dot(paper_sample, vec3(0.299, 0.587, 0.114));

	vec3 paper_hi = mod_col.rgb * vec3(1.06, 1.06, 1.04);
	vec3 paper_lo = mod_col.rgb * vec3(0.88, 0.88, 0.86);
	vec3 col = mix(paper_lo, paper_hi, smoothstep(0.22, 0.82, age_cloud));
	col *= 0.93 + 0.11 * pulp + 0.025 * bamboo_laid + 0.03 * fine_grain;
	col *= 0.95 + paper_value * 0.06;

	// 2. 泼墨地貌浅晕（淡墨湿染，打破大面积空白，同时保持高可读性不抢角色轮廓）
	vec2 warp = vec2(fbm(wp * 0.14 + 3.1), fbm(wp * 0.14 + 9.4)) * 2.6;
	float wash_field = fbm(wp * 0.16 + warp);
	// 中央祭坛净空圈（半径 ~5.2 格）减少墨渍，保持出生点敞亮整洁
	float center_keep = smoothstep(3.2, 7.5, length(wp));
	float ink_wash = smoothstep(0.54, 0.82, wash_field) * center_keep;
	vec3 ink_col = mod_col.rgb * vec3(0.22, 0.22, 0.22);
	col = mix(col, ink_col, ink_wash * 0.34);

	// 3. 披麻皴等高地脉细线（水墨山水地形暗纹）
	float contour_wave = fract(wash_field * 5.5);
	float contour_line = (1.0 - smoothstep(0.0, 0.07, abs(contour_wave - 0.5))) * smoothstep(0.42, 0.72, pulp);
	col = mix(col, ink_col * 0.75, contour_line * 0.16 * center_keep);

	// 4. 世界四周卷轴焦墨毛边晕暗（靠近边界自然渗入深墨）
	vec2 edge_d = min(uv, 1.0 - uv);
	float d = min(edge_d.x, edge_d.y);
	float rag = (fbm(wp * 0.55 + 5.0) - 0.5) * 0.032;
	float border_ink = 1.0 - smoothstep(0.005, 0.065, d + rag);
	vec3 deep_ink = mod_col.rgb * vec3(0.20, 0.20, 0.20);
	col = mix(col, deep_ink, border_ink * 0.82);

	COLOR = vec4(col, mod_col.a);
}
