shader_type canvas_item;

// 角色与拾取物的轻量水墨统一层。
// 保留原贴图的色相与透明度，只把高饱和区域压成墨色层次，并给轮廓补一圈焦墨。
uniform float ink_amount : hint_range(0.0, 1.0) = 0.42;
uniform float contour_amount : hint_range(0.0, 1.0) = 0.52;
uniform vec4 ink_color : source_color = vec4(0.055, 0.045, 0.038, 1.0);

void fragment() {
	vec2 px = TEXTURE_PIXEL_SIZE * 1.35;
	vec4 src = texture(TEXTURE, UV);
	float left_a = texture(TEXTURE, UV - vec2(px.x, 0.0)).a;
	float right_a = texture(TEXTURE, UV + vec2(px.x, 0.0)).a;
	float up_a = texture(TEXTURE, UV - vec2(0.0, px.y)).a;
	float down_a = texture(TEXTURE, UV + vec2(0.0, px.y)).a;
	float neighbour = max(max(left_a, right_a), max(up_a, down_a));
	float outline = clamp(neighbour * (1.0 - src.a) * 1.65, 0.0, 1.0);

	float luminance = dot(src.rgb, vec3(0.299, 0.587, 0.114));
	vec3 paper_wash = vec3(luminance) * vec3(0.92, 0.87, 0.76);
	vec3 washed = mix(src.rgb, paper_wash, ink_amount);
	washed *= 0.94 + 0.08 * luminance;
	vec3 result = mix(washed, ink_color.rgb, outline * contour_amount);

	// COLOR 带着场景中的受击染红 / 稀有度染色，输出时继续保留。
	vec4 vertex = COLOR;
	float alpha = max(src.a, outline * 0.46 * contour_amount);
	COLOR = vec4(result * vertex.rgb, alpha * vertex.a);
}
