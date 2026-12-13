using Godot;

namespace ShanhaiSpiritsSurvivors;

/// <summary>
/// @trace FEEL-001 手柄 / 键鼠识别（v0.0012）：只回答一个问题——「玩家最近用的是手柄还是键鼠」，
/// 界面据此决定提示画「E」还是「A」。没有事件、没有总线：GameRoot._Input 把收到的原始输入交给 Note，
/// 游戏内任何地方读 UsingPad / InteractPrompt。零分配（只做类型判断与赋值）。
/// </summary>
public static class InputDevice
{
	private const float StickThreshold = 0.5f;   // 摇杆推过这个幅度才算「在手柄上操作」

	/// <summary>最近一次有效输入来自手柄。</summary>
	public static bool UsingPad { get; private set; }

	/// <summary>交互键提示文字：键鼠 = E，手柄 = A。</summary>
	public static string InteractPrompt => UsingPad ? GameDefs.PromptPadInteract : GameDefs.PromptKeyInteract;

	/// <summary>GameRoot._Input 调用：按原始输入事件更新「最近使用的设备」。</summary>
	public static void Note(InputEvent e)
	{
		switch (e)
		{
			case InputEventJoypadButton button:
				if (button.Pressed) UsingPad = true;
				break;
			case InputEventJoypadMotion motion:
				if (Mathf.Abs(motion.AxisValue) > StickThreshold) UsingPad = true;
				break;
			case InputEventKey key:
				if (key.Pressed) UsingPad = false;
				break;
			case InputEventMouseButton mouseButton:
				if (mouseButton.Pressed) UsingPad = false;
				break;
			case InputEventMouseMotion:
				UsingPad = false;
				break;
		}
	}

	/// <summary>冒烟专用：直接设定设备（无头环境没有真实手柄）。</summary>
	public static void SetForSmoke(bool pad) => UsingPad = pad;
}
