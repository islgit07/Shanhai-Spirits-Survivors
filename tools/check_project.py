#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""山海幻灵 v0.0021 工程静态自检（离线，不启动 Godot）

检查：工程配置 / 零 autoload / C# 工具链 / 脚本与 UID 配对 /
保留项完整（移动手感常量、GND-001 地板硬约束、白箱、冒烟）/
拆除确认（无战斗/成长/UI 残留引用）/ 零 PNG 白箱链路 / 版本一致。
输出 docs/self-check.json；全过退出 0，任一失败退出 1。
"""
import json
import re
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
DOCS = ROOT / "docs"
VERSION = "0.0021"
# GameRoot 已按职责拆成 partial 文件（P1 重构）。断言按「清单内全部文件拼接」检查，
# 且校验清单与磁盘一致——新增 partial 必须同步清单，否则自检直接红（防止拆分文件绕过回归网）。
# v0.001 平面化：BlockField 的五个 partial 已随平台内核删除，SpiritFollow 的三个 partial 已并回主文件。
EXPECTED_CS = 66

# RUN-LEVEL：等级与经验（击杀 → 经验 → 升级弹三选一 + 血条下方 HUD）单独一分片。
# v0.0012：手感与反馈（受击特效 / YOU DIED / --feel-smoke）单独一分片。
GAMEROOT_PARTS = ["core/GameRoot.cs", "core/GameRoot.Feel.cs", "core/GameRoot.Level.cs", "core/GameRoot.Smoke.cs",
                  "core/GameRoot.Fate.cs"]   # FATE-001 v0.0021：本命树 / 技能点 / 三个主角技能 / --fate-smoke
# v0.0011：PlaneField 按职责拆分——主文件（地面 / 挡路物池 / 查询）、形态生成、效果区与宝箱摆放、--map-smoke。
PLANEFIELD_PARTS = ["gameplay/PlaneField.cs", "gameplay/PlaneField.Formations.cs",
                    "gameplay/PlaneField.Zones.cs", "gameplay/PlaneField.Smoke.cs"]
# v0.0014：Monster 按职责拆成核心（字段/生命周期/受击）+ 移动分片（追击/绕行/开火/接触伤害）
# + 技能分片（狰突进/孟极伏击/足訾号角/诸犍吼退）。新增 partial 必须同步本清单。
MONSTER_PARTS = ["gameplay/Monster.cs", "gameplay/Monster.Movement.cs", "gameplay/Monster.Skills.cs",
                "gameplay/Monster.Ally.cs"]   # FATE-001 v0.0021：倒戈（怪打怪）与失明
checks = []


def check(name, ok, detail=""):
    checks.append({"name": name, "ok": bool(ok), "detail": str(detail)})


def read(path):
    return path.read_text(encoding="utf-8") if path.exists() else ""


def cs(rel):
    return read(ROOT / "scripts" / "csharp" / rel)


def cs_parts(parts):
    return "".join(cs(p) for p in parts)


def glob_names(subdir, pattern):
    return sorted(p.name for p in (ROOT / "scripts" / "csharp" / subdir).glob(pattern))


# 拆分一致性：磁盘上的 partial 文件集合必须与清单完全一致
check("GameRoot partial 拆分清单与磁盘一致（手感在 GameRoot.Feel.cs，等级在 GameRoot.Level.cs，冒烟在 GameRoot.Smoke.cs）",
      glob_names("core", "GameRoot*.cs") == sorted(p.split("/")[-1] for p in GAMEROOT_PARTS),
      ",".join(glob_names("core", "GameRoot*.cs")))
check("SpiritFollow 已合并为单文件（v0.001 平面化：让路 / 身体规则并回主文件，无 partial 残留）",
      [q.name for q in (ROOT / "scripts" / "csharp" / "gameplay").glob("SpiritFollow.*.cs")] == [])
check("冒烟注入与断言已抽到 GameRoot.Smoke.cs（GameRoot.cs 只留自举 + 相机 + 场景装配）",
      "SMOKE_JSON_BEGIN" in cs("core/GameRoot.Smoke.cs")
      and "SMOKE_JSON_BEGIN" not in cs("core/GameRoot.cs")
      and "public partial class GameRoot" in cs("core/GameRoot.Smoke.cs"))
check("PlaneField partial 拆分清单与磁盘一致（形态 / 效果区 / 冒烟各一分片）",
      glob_names("gameplay", "PlaneField*.cs") == sorted(p.split("/")[-1] for p in PLANEFIELD_PARTS),
      ",".join(glob_names("gameplay", "PlaneField*.cs")))
check("Monster partial 拆分清单与磁盘一致（核心 + 移动 + 技能分片）",
      all((ROOT / "scripts" / "csharp" / p).exists() for p in MONSTER_PARTS)
      and "_PhysicsProcess" in cs("gameplay/Monster.Movement.cs")
      and "_PhysicsProcess" not in cs("gameplay/Monster.cs")
      and "TrySpecial" in cs("gameplay/Monster.Skills.cs"),
      ",".join(p.split("/")[-1] for p in MONSTER_PARTS))
root_cs = cs_parts(GAMEROOT_PARTS)
plane_all = cs_parts(PLANEFIELD_PARTS)
monster_all = cs_parts(MONSTER_PARTS)


# ---------------------------------------------------------------- 1. 工程配置
pg = read(ROOT / "project.godot")
check("project.godot 存在", bool(pg))
check("主场景指向 StartPage.tscn", 'run/main_scene="res://scenes/StartPage.tscn"' in pg)
check("工程名为山海幻灵", 'config/name="山海幻灵"' in pg)
check("已删除全部 autoload", "[autoload]" not in pg)
check("Main.tscn 挂 GameRoot.cs", "res://scripts/csharp/core/GameRoot.cs" in read(ROOT / "scenes" / "Main.tscn"))
check("StartPage.tscn 挂 StartPage.cs", "res://scripts/csharp/ui/StartPage.cs" in read(ROOT / "scenes" / "StartPage.tscn"))
check("2D 渲染 gl_compatibility", 'renderer/rendering_method="gl_compatibility"' in pg)
check(f"config/version = {VERSION}", f'config/version="{VERSION}"' in pg)

# ------------------------------------------------------- 1.1 版本口径（升版须知见 docs/versioning.md）
check("冒烟报告版本号读 ProjectSettings（硬编码会漏改，升版必有坑）",
      'application/config/version' in root_cs and '["version"] = "0.' not in root_cs)
overview_text = read(ROOT / "docs" / "overview-v0.003.md")
check(f"overview 现行版本与脚本一致（现行 {VERSION}）",
      f"现行 {VERSION}" in overview_text and f"`{VERSION}`" in overview_text)
versioning_text = read(ROOT / "docs" / "versioning.md")
check("升版流程文档 docs/versioning.md 存在且列全各处口径",
      all(k in versioning_text for k in ("project.godot", "check_project.py", "README.md",
                                         "overview-v0.003.md", "verification-2026-11-15.md",
                                         "self-check.json", "tag")))

# ---------------------------------------------------------------- 2. C# 工具链
csproj_text = read(ROOT / "ShanhaiSpiritsSurvivors.csproj")
check("ShanhaiSpiritsSurvivors.csproj 存在", (ROOT / "ShanhaiSpiritsSurvivors.csproj").exists())
check("使用 Godot.NET.Sdk/4.8.0（v0.001 起随 Steam 版引擎 4.8.0 mono 升级）", "Godot.NET.Sdk/4.8.0" in csproj_text)
check("目标框架 net10.0（Godot 4.8 .NET 版最低要求）", "<TargetFramework>net10.0</TargetFramework>" in csproj_text)
check("C# 运行时探针存在", (ROOT / "tools" / "CSharpToolchainProbe.cs").exists())
sln_path = ROOT / "ShanhaiSpiritsSurvivors.sln"
sln_text = read(sln_path) if sln_path.exists() else ""
check(".NET 导出必需 .sln 且含 ExportDebug/ExportRelease 配置",
      sln_path.exists() and "ExportDebug|Any CPU" in sln_text
      and "ExportRelease|Any CPU" in sln_text)

# ------------------------------------------------- 2.1 导出就绪（配置 + 代码约束）
preset_path = ROOT / "export_presets.cfg"
preset_text = read(preset_path)
check("导出预设 export_presets.cfg 入库（Windows Desktop，产物落 ./export/）",
      preset_path.exists() and 'platform="Windows Desktop"' in preset_text
      and 'export_path="./export/' in preset_text)
check("导出预设：pck 内嵌 + 只启 OpenGL3（对齐 gl_compatibility 渲染器）",
      "binary_format/embed_pck=true" in preset_text
      and "application/export_opengl3=1" in preset_text
      and "application/export_vulkan=0" in preset_text
      and "application/export_d3d12=0" in preset_text)
# 产品名/描述在 project.godot 与预设里各有一份，改名时必须两处同步，这里守住。
check("导出预设产品名 / 描述与 project.godot 一致",
      'application/product_name="山海幻灵"' in preset_text
      and 'application/file_description="山海谷的幻灵师"' in preset_text
      and 'config/description="山海谷的幻灵师"' in pg)
gi = read(ROOT / ".gitignore")
check(".gitignore 排除 .godot/ 与 export/（缓存与产物不入库）",
      ".godot/" in gi and "export/" in gi)
res_write = re.compile(
    r'FileAccess\.Open\(\s*"res://[^"]*"\s*,\s*FileAccess\.ModeFlags\.Write'
    r'|SavePng\(\s*"res://'
    r'|DirAccess\.Open\(\s*"res://[^"]*"\).{0,120}?ModeFlags\.Write')
bad_res_writes = [str(p.relative_to(ROOT)) for p in sorted((ROOT / "scripts").rglob("*.cs"))
                  if res_write.search(read(p))]
check("运行期不写 res://（导出构建下 res:// 只读，可写数据必须走 user://）",
      not bad_res_writes, ",".join(bad_res_writes))

# ---------------------------------------------------------------- 3. 脚本与 UID
cs_files = sorted((ROOT / "scripts").rglob("*.cs"))
gd_files = sorted((ROOT / "scripts").rglob("*.gd"))
check(f"C# 脚本数量 = {EXPECTED_CS}", len(cs_files) == EXPECTED_CS, f"{len(cs_files)} 个")
check("零 GDScript", len(gd_files) == 0, f"{len(gd_files)} 个")
missing_uid = [str(p.relative_to(ROOT)) for p in cs_files
               if not p.with_suffix(p.suffix + ".uid").exists()]
check("全部 .cs 配对 .uid", not missing_uid, ",".join(missing_uid))

# ---------------------------------------------------------------- 4. 输入映射（v0.001 平面：四向移动 + 交互键）
# project.godot 由 4.8 保存成多行（"key": 值），这里统一去掉冒号后的空白再比对。
pg_n = pg.replace(": ", ":")
check("输入映射（8 action：左右上下 WASD + interact=E + pause=ESC/Start + 本命技能 Q + 本命树 Tab；v0.001 跳跃键换成 move_up；ui_accept 键盘三键用于手柄补丁前的键盘确认）",
      all(x in pg_n for x in ("move_left={", "move_right={", "move_down={", "move_up={", "interact={", "pause={",
                                "fate_skill={", "fate_tree={"))
      and "jump={" not in pg_n
      and all(x in pg_n for x in ('"physical_keycode":65', '"physical_keycode":68', '"physical_keycode":83',
                                  '"physical_keycode":87', '"physical_keycode":69'))
      and '"physical_keycode":32' not in pg_n            # 空格（旧跳跃键）已解绑，ui_accept 的 Space 用 keycode=32 不算
      and pg_n.count('"physical_keycode"') == 12         # 6 gameplay + 3 ui_accept + ui_cancel 的 ESC 条目 + 本命技能 Q + 本命树 Tab
      and pg_n.count('"keycode":4194305') == 2)   # ESC：pause 与 ui_cancel 各一份


def _action_events(action):
    start = pg_n.find(action + "={")
    end = pg_n.find("\n}\n", start)
    return pg_n[start:end] if start >= 0 and end > start else ""


_ev = {name: _action_events(name) for name in ("move_left", "move_right", "move_down", "move_up")}
check("手柄映射：左右 = 十字键 13/14 + 左摇杆 axis0 ±1",
      '"button_index":13' in _ev["move_left"] and '"axis":0' in _ev["move_left"] and '"axis_value":-1.0' in _ev["move_left"]
      and '"button_index":14' in _ev["move_right"] and '"axis":0' in _ev["move_right"] and '"axis_value":1.0' in _ev["move_right"])
check("手柄映射：下/上 = 十字键 12/11 + 左摇杆 axis1 ±1（v0.001 新增上）",
      '"button_index":12' in _ev["move_down"] and '"axis":1' in _ev["move_down"] and '"axis_value":1.0' in _ev["move_down"]
      and '"button_index":11' in _ev["move_up"] and '"axis":1' in _ev["move_up"] and '"axis_value":-1.0' in _ev["move_up"])
check("手柄映射：每个 action 的事件数（四向各 3 个：键盘 + 十字键 + 摇杆；交互 2 个：E + 手柄 A）",
      all(_ev[n].count("Object(InputEvent") == 3 for n in _ev)
      and _action_events("interact").count("Object(InputEvent") == 2)
check("手柄映射：事件类型为 Godot 4 joypad button / motion（移动 4 键 4 轴 + 交互 A + 暂停 Start + 菜单四向 4 键 4 轴 + UI 确认/返回 A/B + 本命技能 X + 本命树 L1）",
      pg_n.count("Object(InputEventJoypadButton") == 14   # + 本命技能 X + 本命树 L1（FATE-001）
      and pg_n.count("Object(InputEventJoypadMotion") == 8)
check("手柄 UI 确认：ui_accept 显式含手柄 A（button 0）+ 键盘 Enter/KP/Space，按钮/卡片才能用手柄选中（v0.0012 手柄补丁）",
      '"button_index":0' in _action_events("ui_accept")
      and pg_n.count('"keycode":4194309') == 1   # Enter
      and '"keycode":4194310' in _action_events("ui_accept")   # KP_Enter
      and '"keycode":32' in _action_events("ui_accept"))       # Space
check("手柄 UI 返回：ui_cancel 显式含手柄 B（button 1）+ 键盘 ESC，菜单返回/取消可用手柄",
      '"button_index":1' in _action_events("ui_cancel") and '"keycode":4194305' in _action_events("ui_cancel"))

# ---------------------------------------------------------------- PLANE-001 俯视平面世界（v0.001 大改）
defs = cs("core/GameDefs.cs")   # 数值唯一来源
plane_cs = cs("gameplay/PlaneField.cs")
master_cs = cs("gameplay/Master.cs")
main_tscn = read(ROOT / "scenes" / "Main.tscn")
player_tscn = read(ROOT / "scenes" / "Player.tscn")
# v0.0012 编辑器可操作（GodotPrompter 对齐）：可视节点搬进场景文件，这里把场景文本读进来给下面各段断言用。
def scene(*parts):
    return read(ROOT.joinpath("scenes", *parts))


campfire_tscn = scene("gameplay", "campfire.tscn")
zone_tscn = scene("gameplay", "map_zone.tscn")
chest_tscn = scene("gameplay", "map_chest.tscn")
marker_tscn = scene("gameplay", "spawn_marker.tscn")
game_hud_tscn = scene("ui", "Hud.tscn")
death_tscn = scene("ui", "DeathScreen.tscn")
check("平面世界：GameDefs 常量段齐全（世界半宽/障碍池/半径/间距/净空圈/边距/身体半径/落点环/夹边界）",
      all(k in defs for k in ("WorldHalfSize", "PlaneObstacleCount", "PlaneObstacleRadiusMin",
                              "PlaneObstacleRadiusMax", "PlaneObstacleSpacing", "PlaneClearRadius",
                              "PlaneEdgeMargin", "PlaneSpotAttempts", "MasterBodyRadius",
                              "MonsterBodyRadius", "SpiritRingRadius", "SpiritRingStep", "ClampToWorld"))
      and "WorldHalfSize = 28.0" in defs and "PlaneObstacleCount = 80" in defs
      and "PlaneClearRadius = 5.0" in defs)
check("平面世界：PlaneField 障碍对象池（_Ready 预实例化满额，Build 只重摆位置；游玩中零 Instantiate / QueueFree）",
      "for (int i = 0; i < GameDefs.PlaneObstacleCount; i++)" in plane_cs
      and "public void Build(int seed)" in plane_cs
      and "Rng.Stream(seed, PlaneSeedDomain)" in plane_cs
      and "Instantiate(" not in plane_cs and "QueueFree(" not in plane_cs
      and plane_cs.count("new StaticBody2D") == 1)
check("平面世界：障碍生成约束（篝火净空圈内不放 + 障碍之间留空隙 + 不贴世界边）",
      "GameDefs.PlaneClearRadius + radius" in plane_cs
      and "GameDefs.PlaneObstacleSpacing" in plane_cs and "GameDefs.PlaneEdgeMargin" in plane_cs)
check("平面世界：边界不做碰撞体，三类移动体各自夹回世界内（ClampToWorld）",
      "public static Vector2 ClampToWorld" in defs
      and all("GameDefs.ClampToWorld(" in c for c in (master_cs, monster_all,
                                                       cs("gameplay/SpiritFollow.cs")))
      and 'type="StaticBody2D"' not in main_tscn)
check("平面世界：地面 / 格线程序化零 PNG（_Draw 一次性画格线 + 纯色底）",
      "GridLines" in plane_cs and "public override void _Draw()" in plane_cs
      and "PlaneGroundTint" in plane_cs and "PlaneGridTint" in plane_cs and ".png" not in plane_cs)
check("平面世界：昼夜 = 世界整体叠色调（夜压暗偏冷 / 昼暖色），不再用侧视背景图",
      "NightBackdropTint" in plane_cs and "PlaneDayTint" in plane_cs and "public void SetNight" in plane_cs
      and "SetWorldNight(true)" in root_cs and "SetWorldNight(false)" in root_cs
      and "bg_eclipse" not in root_cs and "bg_dusk" not in root_cs)
check("平面世界：Main.tscn 挂 PlaneField、不再挂 BlockField / Backdrop；世界按 Y 排深度",
      'name="PlaneField" type="Node2D"' in main_tscn and "PlaneField.cs" in main_tscn
      and "BlockField" not in main_tscn and "Backdrop" not in main_tscn
      and main_tscn.count("y_sort_enabled = true") >= 6 and "y_sort_enabled = true" in player_tscn)
check("平面世界：主角八方向移动（GetVector 四向 + Floating + 加减速 + 夹边界；无重力 / 跳跃 / 落地）",
      "Input.GetVector(ActLeft, ActRight, ActUp, ActDown)" in master_cs
      and "MotionModeEnum.Floating" in master_cs
      and "Velocity.MoveToward(drive * speed" in master_cs
      and "GameDefs.MasterGroundAccel" in master_cs and "GameDefs.MasterGroundDecel" in master_cs
      and all(x in defs for x in ("MasterMoveSpeed = 8.0", "MasterGroundAccel = 90.0", "MasterGroundDecel = 110.0"))
      and not any(x in master_cs for x in ("Gravity", "IsOnFloor", "jump", "DustScene")))
check("平面世界：主角输入用缓存 StringName（不在物理帧里新建字符串）",
      all(f'StringName Act{x} = new("' in master_cs for x in ("Left", "Right", "Up", "Down")))
check("平面世界：主角场景 = 脚底圆碰撞 + 贴图原点在脚底（Y 排深度的基准）",
      "CircleShape2D" in player_tscn and "CapsuleShape2D" not in player_tscn
      and "radius = 0.35" in player_tscn and "offset = Vector2(0, -256)" in player_tscn)
check("平面世界：相机两轴跟随并夹在世界内",
      "Mathf.Clamp(Player.GlobalPosition.X" in root_cs and "Mathf.Clamp(Player.GlobalPosition.Y" in root_cs
      and "Lerp" in root_cs)
check("平面世界：开局按种子铺障碍 + 主角出生在篝火下方（篝火在世界原点）",
      "_plane.Build(seed)" in root_cs and "GameDefs.PlayerSpawnPos" in root_cs
      and "CampfirePos = Vector2.Zero" in defs and "GetNode<PlaneField>(\"PlaneField\")" in root_cs)
check("平面世界：刷怪落点 = 玩家周围圆环（随机角度 + 避开障碍 + 不出世界），不再固定在地面线上",
      "public Vector2 RingSpot" in cs("gameplay/MonsterField.cs") and "_plane.IsFree(" in cs("gameplay/MonsterField.cs")
      and "RingSpot(" in cs("gameplay/NightDirector.cs")
      and "Vector2.FromAngle(angle)" in cs("gameplay/MonsterField.cs"))
check("平面世界：主冒烟断言锚点（障碍/种子稳定/右移/上移/斜走/障碍阻挡/世界边界/种子徽章）",
      all(k in root_cs for k in ("plane_obstacles_ok", "plane_seed_stable", "player_moved_right", "player_moved_up",
                                 "player_diagonal_ok", "obstacle_blocks_ok", "world_clamp_ok", "seed_ui_ok")))

# ---------------------------------------------------------------- PLANE-002 地图内容（v0.0011）
zone_visual_cs = cs("gameplay/MapZoneVisual.cs")   # 效果区外观（v0.0012 起是独立脚本，挂在 map_zone.tscn 的 Visual 上）
zone_cs = cs("gameplay/MapZone.cs")
chest_cs = cs("gameplay/MapChest.cs")
formations_cs = cs("gameplay/PlaneField.Formations.cs")
zones_cs = cs("gameplay/PlaneField.Zones.cs")
map_smoke_cs = cs("gameplay/PlaneField.Smoke.cs")
monster_cs = monster_all
check("地图内容：GameDefs 常量段齐全（形态 / 枯木 / 四种效果区 / 宝箱）",
      all(k in defs for k in ("FormationCountMin", "FormationCountMax", "FormationMinDist", "FormationStoneGap",
                              "RingRadius", "RingOpening", "WallStoneCountMin", "WallStoneCountMax", "BoulderCountMin",
                              "PondRadiusMin", "PondRadiusMax",
                              "DeadwoodCountMin", "DeadwoodCountMax", "DeadwoodRadius", "DeadwoodBreakPad",
                              "ZoneMudCountMin", "ZoneMudCountMax", "ZoneMudRadiusMin", "MudSpeedMul",
                              "ZoneSpringCount", "ZoneSpringRadius", "SpringHealInterval",
                              "ZoneThornsCountMin", "ZoneThornsCountMax", "ThornsDamage", "ThornsInterval",
                              "ZoneWindCountMin", "ZoneWindCountMax", "ZoneWindLengthMin", "ZoneWindWidth", "WindSpeedMul",
                              "ZoneGap", "ChestCountMin", "ChestCountMax", "ChestSouls", "ChestSize")))
check("地图内容：平衡起点数值（泥地 ×0.7 / 灵泉 2 个每 3 秒回 1 / 荆棘每秒 1 伤 / 疾风 ±40% / 宝箱 30 魂魄）",
      all(x in defs for x in ("FormationCountMin = 4", "MudSpeedMul = 0.7", "ZoneSpringCount = 2",
                              "SpringHealInterval = 3.0", "ThornsInterval = 1.0", "ThornsDamage = 1",
                              "WindSpeedMul = 0.4", "ChestSouls = 30", "PlaneObstacleCount = 80")))
check("地图内容：每种形态至少一个且顺序洗牌（石环 / 断墙 / 巨石阵 / 水塘；第 5 个随机补）",
      "Formation.Ring, Formation.Wall, Formation.Boulders, Formation.Pond" in formations_cs
      and "HasAllFormationKinds" in formations_cs and "RandiRange(0, i)" in formations_cs
      and "Formation kind = bag[f]" in formations_cs)
check("地图内容：四种形态实现（石环留开口 / 断墙正中留缺口 / 巨石阵 / 水塘）",
      all(x in formations_cs for x in ("case Formation.Ring:", "GameDefs.RingOpening", "case Formation.Wall:",
                                       "if (k == count / 2) continue;", "case Formation.Boulders:",
                                       "GameDefs.BoulderSpread", "ObstacleKind.Pond"))
      and "TruncateObstacles(before)" in formations_cs)   # 没摆完整就整体作废，不留半截
check("地图内容：通行性规则——同形态内空隙 ≥ FormationStoneGap、其余 ≥ PlaneObstacleSpacing、都不进篝火净空圈",
      "GameDefs.FormationStoneGap : GameDefs.PlaneObstacleSpacing" in plane_all
      and "public float MinGapMargin()" in plane_cs
      and "if (pos.Length() < GameDefs.PlaneClearRadius + radius) return false;" in plane_cs)
check("地图内容：挡路物池带种类（石头 / 水塘 / 枯木共用一个池），枯木撞碎后取消碰撞并移出挡路物",
      "enum ObstacleKind { Rock, Pond, Deadwood }" in plane_cs
      and "OnBreakEntered" in plane_cs and "BrokenDeadwood" in plane_cs
      and "SetDeferred(CollisionShape2D.PropertyName.Disabled, true)" in plane_cs   # 物理回调里改碰撞必须延迟
      and "DeadwoodBreakPad" in plane_cs)
check("地图内容：效果区 = 不挡路的 Area2D（mask=角色），四种，进出走信号；灵泉 / 荆棘只在有人进来时才计时",
      "enum ZoneKind { Mud, Spring, Thorns, Wind }" in zone_cs
      and "collision_layer = 0" in zone_tscn and "collision_mask = 4" in zone_tscn   # 碰撞层写在场景里
      and 'GetNode<CollisionShape2D>("Circle")' in zone_cs and 'GetNode<CollisionShape2D>("Rect")' in zone_cs
      and "StaticBody2D" not in zone_cs
      and "BodyEntered += OnEntered" in zone_cs and "BodyExited += OnExited" in zone_cs
      and "if (_inside.Count == 1)" in zone_cs and "if (_inside.Count == 0) SetPhysicsProcess(false);" in zone_cs
      and "Kind is not (ZoneKind.Spring or ZoneKind.Thorns)" in zone_cs
      and "SpringHealInterval" in zone_cs and "ThornsInterval" in zone_cs)
check("地图内容：效果区经 IZoneTarget 向下通知，主角与怪同口径（泥地减速；荆棘都受伤；回血只对主角）",
      "interface IZoneTarget" in zone_cs
      and "CharacterBody2D, IZoneTarget" in master_cs and "CharacterBody2D, IZoneTarget" in monster_cs
      and "InMud ? GameDefs.MudSpeedMul : 1f" in master_cs and "InMud ? GameDefs.MudSpeedMul : 1f" in monster_cs
      and "if (node is Master master) master.TakeDamage(GameDefs.ThornsDamage);" in zone_cs
      and "else if (node is Monster monster) monster.TakeDamage(GameDefs.ThornsDamage);" in zone_cs
      and "private void TickSpring(float dt)" in zone_cs
      and "player.HealTo(target)" in zone_cs)
check("地图内容：疾风带按自身速度百分比叠加，站着不动不漂（怪逆风仍能挪进来，不会卡在波次外）",
      "input != Vector2.Zero && _wind != Vector2.Zero" in master_cs
      and "GameDefs.WindSpeedMul * speed" in monster_cs
      and "if (dir != Vector2.Zero && _wind != Vector2.Zero)" in monster_cs)
check("地图内容：回血唯一入口 Heal（不超上限、已死亡忽略、发 HealthChanged 让 HUD 重绘）",
      "public void Heal(int amount)" in master_cs
      and "if (Dead || amount <= 0 || Hp >= GameDefs.MasterMaxHp) return;" in master_cs
      and "EmitSignal(SignalName.HealthChanged, Hp)" in master_cs)
check("地图内容：效果区摆放规则（不进净空圈 / 不压挡路物 / 彼此留 ZoneGap，泥地除外）",
      "ZoneClearOfBlockers" in zones_cs and "ZoneApartFromOthers" in zones_cs
      and "kind != ZoneKind.Mud && !ZoneApartFromOthers" in zones_cs
      and "GameDefs.PlaneClearRadius + extent + 0.5f" in zones_cs and "GameDefs.ZoneGap" in zones_cs)
check("地图内容：宝箱只有玩家能开、得 ChestSouls 魂魄、开过即回池；宝箱不在效果区里、彼此至少隔 6 格",
      "SaveGame.AddSouls(GameDefs.ChestSouls)" in chest_cs and "body is not Master" in chest_cs
      and "OpenedByPlayerEventHandler" in chest_cs and "!IsFree(pos, 0.7f) || IsInAnyZone(pos)" in zones_cs
      and "DistanceTo(_chests[i].GlobalPosition) < 6f" in zones_cs)
check("地图内容：效果区 / 宝箱 / 地图全部对象池化，游玩中零 Instantiate / QueueFree",
      all(x not in c for c in (plane_all, zone_cs, chest_cs) for x in ("Instantiate(", "QueueFree("))
      and "EnsureZonePools()" in plane_cs)
check("地图内容：效果区外观程序化零 PNG（MapZoneVisual._Draw 画圆 / 圆环 / 荆棘星形 / 疾风带矩形加箭头；颜色是导出属性）",
      zone_visual_cs is not None and ".png" not in zone_visual_cs and "DrawColoredPolygon" in zone_visual_cs
      and "DrawSetTransform" in zone_visual_cs and "[Export] public Color WindTint" in zone_visual_cs
      and "DrawCircle" in zone_visual_cs)
check("地图内容：--map-smoke 十条断言（预算 / 通行 / 种子稳定 / 泥地×2 / 灵泉 / 荆棘 / 疾风 / 宝箱 / 枯木）",
      "MAP_SMOKE_JSON_BEGIN" in map_smoke_cs
      and all(k in map_smoke_cs for k in ("map_budget_ok", "map_passable_ok", "map_seed_stable_ok",
                                          "map_mud_slows_ok", "map_mud_slows_monster_ok", "map_spring_heals_ok",
                                          "map_thorns_damage_ok", "map_wind_boosts_ok", "map_chest_opens_ok",
                                          "map_deadwood_breaks_ok")))
check("地图内容：主冒烟与地图冒烟共用同一通行性判据 MinGapMargin；主冒烟三段移动留在篝火净空圈内",
      "MinGapMargin()" in root_cs and "MinGapMargin()" in map_smoke_cs
      and "player_moved_right" in root_cs and "player_moved_up" in root_cs and "player_diagonal_ok" in root_cs)

# ---------------------------------------------------------------- 10. MONSTER-001 怪物系统（v0.0007，v0.001 平面版）
monster_cs = monster_all
mfield_cs = cs("gameplay/MonsterField.cs")
monster_tscn = read(ROOT / "scenes" / "monsters" / "monster_shambler.tscn")
check("怪物系统：GameDefs 常量段齐全（血量/无敌/追速/卡住绕行/身体半径/接触伤害/池容量/上限/死亡定格）",
      all(k in defs for k in ("MasterMaxHp", "MasterInvulnTime", "MonsterContactDamage",
                              "MonsterMoveSpeed", "MonsterStuckTime", "MonsterSteerTime",
                              "MonsterBodyRadius",
                              "MonsterSpawnMinDist", "MonsterSpawnMaxDist", "MonsterPoolSize",
                              "MonsterMaxActive", "MonsterSize", "DeathRestartDelay"))
      and "MasterMaxHp = 8" in defs and "MonsterPoolSize = 160" in defs)
check("怪物系统：平面追击怪场景（CharacterBody2D + 脚底圆 + shambler 贴图 + Touch 感应区 mask=LayerActor）",
      (ROOT / "scenes" / "monsters" / "monster_shambler.tscn").exists()
      and "Monster.cs" in monster_tscn and "enemy_shambler.png" in monster_tscn
      and 'name="Touch" type="Area2D"' in monster_tscn and "collision_mask = 4" in monster_tscn
      and ("CircleShape2D" in monster_tscn or "CapsuleShape2D" in monster_tscn) and "RectangleShape2D" not in monster_tscn)
check("怪物系统：感应圈半径大于双方脚底圆半径和（0.35+0.3=0.65，否则物理阻挡先于感应永不触发）",
      "radius = 0.4" in monster_tscn)   # v0.0012：用户反馈碰撞太大，感应范围 0.8 → 0.5；随后用户在编辑器里改成胶囊，换算后 r=0.4
check("怪物系统：怪加入 EnemyGroup + 平面二维直追 + 被障碍挡住沿切线绕行（无跳跃 / 无移动内核）",
      "AddToGroup(GameDefs.EnemyGroup)" in monster_cs
      and "MotionModeEnum.Floating" in monster_cs and "_steerTime" in monster_cs
      and "GameDefs.MonsterSteerTime" in monster_cs and "GameDefs.MonsterStuckTime" in monster_cs
      and "PlatformMover" not in monster_cs and "IBounceable" not in monster_cs)
check("怪物系统：怪与怪 / 怪与随从互不碰撞（mask 只有障碍，为大量刷怪留余量）",
      "CollisionMask = GameDefs.LayerSolid;" in monster_cs and "collision_mask = 1" in monster_tscn)
check("怪物系统：接触伤害走 Area2D 信号维护布尔（逐帧零重叠查询）",
      "BodyEntered" in monster_cs and "BodyExited" in monster_cs
      and "_touchingPlayer" in monster_cs and "GetOverlappingBodies" not in monster_cs)
check("怪物系统：MonsterField 对象池（预实例化 + 上限拒绝 + 回收屏外 + 开局清空）",
      "MonsterPoolSize" in mfield_cs and "MonsterMaxActive" in mfield_cs
      and "-10000" in mfield_cs and "ReleaseAll" in mfield_cs and "PushWarning" in mfield_cs
      and "调试刷怪跳过" in mfield_cs)   # 调试刷怪上限一只（用户指定，不堆积）
check("怪物系统：Main.tscn 挂 MonsterField + HUD 调试刷怪按钮",
      "MonsterField.cs" in main_tscn
      and 'name="MonsterField"' in main_tscn
      and "调试：刷一只怪" in read(ROOT / "scenes" / "ui" / "CompanionHud.tscn")
      and "SpawnNearPlayer" in cs("ui/CompanionHud.cs"))
check("怪物系统：死亡回开始页（Died 信号 + 定格延迟 + 存活防护 + 冒烟锚点）",
      "Died" in root_cs and "PlayerDiedSeen" in root_cs
      and "StartPage.tscn" in root_cs and "DeathRestartDelay" in root_cs
      and "IsInstanceValid" in root_cs)
check("怪物系统：HP HUD（长条进度 + 生命数值 + HealthChanged 重绘；节点在 Hud.tscn，脚本只取引用不 new）",
      "BindHud" in root_cs and 'Root/TopLeft/HpPanel/HpBox/HpLabel' in root_cs
      and 'Root/TopLeft/HpPanel/HpBox/HpBar' in root_cs and "HealthChanged" in root_cs
      and "UpdateHpHud" in root_cs and 'Localization.T("hp"' in root_cs)
check("怪物系统：--monster-smoke 独立冒烟（池/生成/横竖双向追踪/复用/接触/无敌/上限/死亡/血量/魂魄/近战/迎击）",
      "MONSTER_SMOKE_JSON_BEGIN" in mfield_cs
      and all(k in mfield_cs for k in ("monster_pool_ok", "monster_spawn_ok",
                                       "monster_chase_ok", "monster_chase_2d_ok", "monster_pool_reuse_ok",
                                       "monster_contact_damage_ok", "monster_invuln_ok",
                                       "monster_cap_ok", "monster_death_ok",
                                       "monster_hp_damage_ok", "monster_die_release_ok",
                                       "soul_drop_ok", "companion_attack_ok", "soul_pickup_ok",
                                       "companion_engage_ok")))
check("怪物系统：等帧协程收口 SmokeFlags.WaitPhysicsFrames（follow / monster 冒烟共用）",
      "WaitPhysicsFrames" in cs("core/SmokeFlags.cs") and "WaitPhysicsFrames" in mfield_cs)
check("怪物系统：主冒烟新增怪物池就绪断言", "monster_field_ready" in root_cs)


# ---------------------------------------------------------------- 11. NIGHT-001 昼夜波次（v0.0008）
night_cs = cs("gameplay/NightDirector.cs")
campfire_cs = cs("gameplay/Campfire.cs")
check("昼夜波次：GameDefs 常量段齐全（20 波/刷怪间隔/波间休整/祈祷时长/篝火半径/夜背景）",
      all(k in defs for k in ("NightWaveTotal", "WaveSpawnInterval", "WaveBreatherTime",
                              "CampfireHoldTime", "CampfireRange", "CampfirePos",
                              "NightBackdropTint"))
      and "NightWaveTotal = 20" in defs and "WaveBreatherTime = 5.0" in defs
      and "CampfireHoldTime = 3.0" in defs)
check("昼夜波次：状态机（点燃→波内刷怪→等清场→波间休整；20 波清完 = RunWon 胜利，不再刷怪）",
      "enum Phase" in night_cs and "Phase.Spawning" in night_cs and "Phase.Clearing" in night_cs
      and "Phase.Breather" in night_cs and "Phase.RunWon" in night_cs
      and "Phase.NightDeep" not in night_cs
      and "NightWaveTotal" in night_cs and "DissolveAll" in night_cs)
check("昼夜波次 v0.0009：波次跨夜不清零（Dawn 不重置 Wave；已清完才 Wave++，否则整波重刷）",
      "_waveCleared" in night_cs and "if (_waveCleared) Wave++" in night_cs
      and "Wave = 0" in night_cs.split("public void Dawn()")[0].split("public void ResetToDay()")[1]
      and "Wave = 0" not in night_cs.split("public void Dawn()")[1].split("public override void _PhysicsProcess")[0]
      and "_waveCleared = true;" in night_cs.split("case Phase.Clearing:")[1].split("case Phase.Breather:")[0])
check("昼夜波次 v0.0009：20 波坚持 = 胜利（清完第 NightWaveTotal 波发 RunWon；信号向上，GameRoot 结算）",
      "RunWonEventHandler" in night_cs and "EmitSignal(SignalName.RunWon)" in night_cs
      and "Wave >= GameDefs.NightWaveTotal" in night_cs
      and "_night.RunWon += OnRunWon" in root_cs and "PlayerWon" in root_cs
      and "VictoryRestartDelay" in root_cs and "VictoryRestartDelay = " in defs
      and "_companionOffer.Open()" not in root_cs.split("private void OnRunWon()")[1].split("OnPlayerDied()")[0])
check("昼夜波次：点燃/祈祷信号向上，GameRoot 裁决（Director 只管状态，弹窗/背景在根）",
      "IgniteRequested" in campfire_cs and "DawnPrayerCompleted" in campfire_cs
      and "OnIgniteRequested" in root_cs and "OnDawnPrayerCompleted" in root_cs
      and "NightDirector.Phase.Day" in root_cs)
check("昼夜波次：篝火交互走 interact action（E 键，StringName 缓存）",
      'InteractAction' in campfire_cs and '"interact"' in campfire_cs
      and 'StringName InteractAction' in campfire_cs)
check("昼夜波次：祈祷不受伤约束（受伤 HealthChanged 即重置进度）",
      "OnPlayerHealthChanged" in campfire_cs and "_holdTime = 0f" in campfire_cs
      and "HealthChanged" in campfire_cs)
check("昼夜波次：篝火外观在场景 campfire.tscn 里（木堆 Sprite2D + GPU 火焰粒子，点燃才发射）；脚本零 PNG、不 new 节点",
      'type="GPUParticles2D"' in campfire_tscn and 'name="LogA"' in campfire_tscn
      and 'type="Area2D"' in campfire_tscn and "visibility_rect" in campfire_tscn
      and "AddChild" not in campfire_cs   # 不在代码里造节点（只允许值类型 new Vector2 等）
      and "Emitting = lit" in campfire_cs and ".png" not in campfire_cs)
check("昼夜波次：天亮消散（DissolveAll 原地掉魂魄 + 淡出回池，不走击杀口径）",
      "DissolveAll" in mfield_cs and "天亮消散" in mfield_cs
      and "_souls?.SpawnAt" in mfield_cs)
check("昼夜波次：天亮升级 = 复用随从三选一弹窗（自动弹出，自带暂停）",
      "_companionOffer.Open()" in root_cs and "CompanionOfferNode" in root_cs
      and "night_offer_ok" in night_cs)
check("昼夜波次：昼夜切换 = 平面世界整体叠色调（夜 NightBackdropTint / 昼 PlaneDayTint）",
      "NightBackdropTint" in plane_cs and "PlaneDayTint" in plane_cs
      and "SetWorldNight(true)" in root_cs and "SetWorldNight(false)" in root_cs)
check("昼夜波次：HUD（顶部昼夜状态文本缓存去重 + 祈祷进度条；节点在 Hud.tscn，_Process 里不拼字符串）",
      "BindHud" in root_cs and 'Root/PhaseLabel' in root_cs and 'Root/PrayerBar' in root_cs
      and "if (phase != _lastPhase || _night.Night != _lastNight" in root_cs
      and "UpdateNightHud" in root_cs and "_lastPhaseText" in root_cs)
check("昼夜波次：--night-smoke 十三条断言（白天起步/点燃/波1刷出/清场休整/每波只数/波2推进/祈祷重置/天亮/消散/三选一/再点燃接第3波/20波胜利）",
      "NIGHT_SMOKE_JSON_BEGIN" in night_cs
      and all(k in night_cs for k in ("night_day_start", "night_ignite_ok", "night_wave1_spawn_ok",
                                      "night_wave1_clear_ok", "night_wave_count_ok", "night_wave2_ok", "night_breather_ok",
                                      "night_prayer_reset_ok", "night_dawn_ok", "night_dawn_dissolve_ok",
                                      "night_offer_ok", "night_relight_ok", "night_victory_ok"))
      and "Wave == 3 && root.Campfire.Lit" in night_cs and "SetWaveForSmoke" in night_cs)
check("昼夜波次：主冒烟新增白天起步断言 + BeginRun 重置昼夜状态",
      "night_day_start" in root_cs and "ResetToDay" in root_cs and "SetWorldNight(false)" in root_cs)

check("世界根保留相机跟随", "Lerp" in root_cs)


# ---------------------------------------------------------------- 6. 平面世界零 PNG 链路 / 开始页
check("平面世界零 PNG：PlaneField.cs 不引用任何贴图（地面 / 格线 / 障碍全程序化）",
      ".png" not in plane_cs and "ArtBank.MakeBox" in plane_cs and "Polygon2D" in plane_cs)
check("纯色纹理由 ArtBank 运行时生成（不依赖资源文件）",
      "PlainTexture" in cs("core/ArtBank.cs") and "MakeFallback" in cs("core/ArtBank.cs"))

start = cs("ui/StartPage.cs")
start_tscn = read(ROOT / "scenes" / "StartPage.tscn")
check("开始页键盘导航（grab_focus + 上下焦点链）",
      "GrabFocus" in start and "FocusNeighbor" in start)
check("开始页 Help 节点保留（按键说明另处实现，不锁死文案）",
      'node name="Help" type="Label"' in start_tscn)
check("--smoke 从开始页自动进游戏（不挂死）",
      "IsSmokeRequested" in start and ("ChangeSceneToFile" in start or "InkTransition.ChangeScene" in start))

# ---------------------------------------------------------------- 7. 拆除确认 / 7a. 平台内核拆除确认
all_cs = "".join(read(p) for p in cs_files)
for gone in ["SpeciesDef", "OfferKind", "LegionUnit", "WildSpawner", "EssencePickup",
             "Projectile", "RunPhase", "SpiritTier", "class Hud", "class MainMenu",
             "static class Meta", "static class Run ", "class Signals"]:
    check(f"战斗/成长/UI 已拆除：{gone}", gone not in all_cs)
# 横板平台内核已整体移除（用户确认「直接删除」）：以下标识符 / 文件不得回潮，回潮即红。
for gone in ["PlatformMover", "BlockField", "IStandableGrid", "IBlockGeometry", "IBounceable",
             "MoveTuning", "SpiritPathfinder", "SpiritNavProfile", "LayerY(", "GroundY", "FallKillY",
             "LayerOneWay", "LayerSpiritTop", "IsOnFloor", "Whitebox", "MapSeedProbe"]:
    check(f"平台内核已拆除：{gone}", gone not in all_cs)
check("平台内核已拆除：白箱场景 / 方块场景 / 地图探针 / 地形配置卡片文件不存在",
      not (ROOT / "scenes" / "Whitebox.tscn").exists()
      and not (ROOT / "scenes" / "blocks").exists()
      and not (ROOT / "tools" / "MapSeedProbe.cs").exists()
      and not (ROOT / "resources" / "maps").exists())
check("平台内核已拆除：工程里没有重力 / 跳跃输入（jump action、Gravity 常量）",
      "GameDefs.Gravity" not in all_cs and "MasterJumpSpeed" not in all_cs and '"jump"' not in all_cs)


# ---------------------------------------------------------------- 7b. 随从系统第 1 块（数据底座）
# 用户术语：随从 = 主角养的灵兽。本块只做「游戏知道有哪些随从」，技能/选择/界面/跟随均未实现。
spirit_def = cs("gameplay/SpiritDef.cs")
spirit_cat = cs("gameplay/SpiritCatalog.cs")
spirit_root = root_cs
check("随从系统：SpiritDef 是 [GlobalClass] : Resource 数据卡",
      "[GlobalClass]" in spirit_def and "partial class SpiritDef : Resource" in spirit_def)
check("随从系统：SpiritDef 只有身份字段（Id / DisplayName / Lore），零技能/升级字段",
      all(f"public string {p} {{ get; set; }}" in spirit_def for p in ("Id", "DisplayName", "Lore"))
      and not any(k in spirit_def for k in ("Skill", "Ability", "Attack", "Damage", "Upgrade", "Follow"))
      and "public int Level" not in spirit_def and "Experience" not in spirit_def)
check("随从系统：SpiritCatalog 静态类扫目录并自动发现定义卡（加卡零代码）",
      "public static class SpiritCatalog" in spirit_cat
      and 'SpiritsDir = "res://resources/spirits"' in spirit_cat
      and "DirAccess.Open" in spirit_cat and "ListDirBegin" in spirit_cat
      and "is SpiritDef def" in spirit_cat and "TrimSuffix(\".remap\")" in spirit_cat)
check("随从系统：目录按 Id 升序（确定性）+ 重复 Id 告警",
      "OrderBy(s => s.Id, StringComparer.Ordinal)" in spirit_cat
      and "重复 Id" in spirit_cat and "ClearCache" in spirit_cat)
check("随从系统：三张本命定义卡存在且挂 SpiritDef 脚本、身份字段齐全",
      all((ROOT / "resources" / "spirits" / f"{sid}.tres").exists()
          for sid in ("zhulong", "taotie", "qiongqi"))
      and all('script_class="SpiritDef"' in read(ROOT / "resources" / "spirits" / f"{sid}.tres")
              and "SpiritDef.cs" in read(ROOT / "resources" / "spirits" / f"{sid}.tres")
              for sid in ("zhulong", "taotie", "qiongqi"))
      and all(f'Id = "{sid}"' in read(ROOT / "resources" / "spirits" / f"{sid}.tres")
              and "DisplayName =" in read(ROOT / "resources" / "spirits" / f"{sid}.tres")
              and "Lore =" in read(ROOT / "resources" / "spirits" / f"{sid}.tres")
              for sid in ("zhulong", "taotie", "qiongqi")))
check("随从系统：GameRoot 启动时加载目录并打印，冒烟有 spirits_catalog_ok 断言与证据字段",
      "SpiritCatalog.All" in spirit_root
      and "[BOOT] spirits=" in spirit_root
      and '"spirits_catalog_ok"' in spirit_root
      and all(k in spirit_root for k in ("spirits_count", "spirits_ids", "spirits_names")))
check("随从系统：数据卡无技能/升级/跟随字段（技能由用户自行设计，跟随留后续块）",
      "Follow" not in spirit_def and "Skill" not in spirit_def
      and "public int Level" not in spirit_def and "Summon" not in spirit_def)

# ---------------------------------------------------------------- 7c. 随从系统第 2 块（本命选择 + tscn 实体）
pet_scene = read(ROOT / "scenes" / "spirits" / "spirit_pet.tscn")
pet_cs = cs("gameplay/SpiritPet.cs")
group_cs = cs("gameplay/SpiritFollowGroup.cs")
select_cs = cs("ui/SpiritSelect.cs")
select_tscn = read(ROOT / "scenes" / "ui" / "SpiritSelect.tscn")
start_cs = read(ROOT / "scripts" / "csharp" / "ui" / "StartPage.cs")
all_spirit_cards = "".join(read(ROOT / "resources" / "spirits" / f"{sid}.tres")
                           for sid in ("zhulong", "taotie", "qiongqi"))
check("随从第2块：SpiritDef 加占位色 Tint，三张卡各填一个互异颜色（换色区分）",
      "public Color Tint { get; set; }" in spirit_def
      and all("Tint = Color(" in read(ROOT / "resources" / "spirits" / f"{sid}.tres")
              for sid in ("zhulong", "taotie", "qiongqi"))
      and len(set(re.findall(r"Tint = Color\(([^)]*)\)", all_spirit_cards))) == 3)
check("随从第2块：spirit_pet.tscn 引用 pet.png + SpiritPet.cs，随从由场景实例化非纯代码拼节点",
      (ROOT / "scenes" / "spirits" / "spirit_pet.tscn").exists()
      and "pet.png" in pet_scene and "SpiritPet.cs" in pet_scene
      and 'type="Sprite2D"' in pet_scene
      and "pet.png" in pet_cs and "partial class SpiritPet : CharacterBody2D" in pet_cs
      and "GD.Load<PackedScene>" in select_cs and "Instantiate<SpiritPet>()" in select_cs
      and "SpiritPetScenePath" in spirit_root and "Instantiate<SpiritPet>()" in group_cs)
check("随从第2块：SpiritPet.Setup 套身份色 Tint 并按 pet.png 像素等比缩放（不拉伸；世界里的大小写在场景里，界面卡片才按像素算）",
      "_sprite.Modulate = tint" in pet_cs and "def.Tint" in pet_cs
      and "uniform" in pet_cs and 'scale = Vector2(0.001969, 0.001969)' in pet_scene
      and "displayHeight" in pet_cs and "AppliedTint" in pet_cs
      and "TexturePath" in pet_cs)
check("随从第2块：SpiritSelect 从目录动态生成卡（加随从零代码）+ 写 SceneTree meta 选中",
      "SpiritCatalog.All" in select_cs and "petScene.Instantiate<SpiritPet>()" in select_cs
      and "SpiritCatalog.ChosenIdMeta" in select_cs and "SetMeta" in select_cs
      and ("ChangeSceneToFile" in select_cs or "InkTransition.ChangeScene" in select_cs) and "IsSmokeRequested" in select_cs
      and "AutoPickSmoke" in select_cs)
check("随从第2块：选择场景存在且含标题/提示/卡片容器/操作说明，开始页改跳选择页",
      (ROOT / "scenes" / "ui" / "SpiritSelect.tscn").exists()
      and '"Cards" type="HBoxContainer"' in select_tscn
      and 'text = "选择本命灵兽"' in select_tscn
      and "SpiritSelect.cs" in select_tscn
      and 'res://scenes/ui/SpiritSelect.tscn' in start_cs)
check("随从第2块：GameRoot 读 meta 选本命、交给 SpiritFollowGroup 生成、冒烟断言与证据齐全",
      "SpiritCatalog.ChosenIdMeta" in spirit_root
      and "HasMeta" in spirit_root and "GetMeta" in spirit_root
      and "SpiritGroup" in spirit_root and "RefreshCompanions" in spirit_root
      and '"fate_companion_ok"' in spirit_root and '"spirits_tints_ok"' in spirit_root
      and all(k in spirit_root for k in ("fate_chosen_id", "fate_chosen_name",
                                          "fate_companion_id", "fate_companion_texture",
                                          "fate_companion_tint", "spirits_tints")))

# ---------------------------------------------------------------- 7f. SPIRIT-FOLLOW 随从跟随（v0.001 平面版）
follow_cs = cs("gameplay/SpiritFollow.cs")
group_cs = cs("gameplay/SpiritFollowGroup.cs")
follow_defs = cs("core/GameDefs.cs")
follow_master = cs("gameplay/Master.cs")
follow_offer = cs("ui/CompanionOffer.cs")
follow_main = read(ROOT / "scenes" / "Main.tscn")

check("随从跟随：随从是 CharacterBody2D + CollisionShape2D（保留真实碰撞体形状，非纯贴图）",
      'name="SpiritPet" type="CharacterBody2D"' in pet_scene
      and 'type="CollisionShape2D"' in pet_scene and "CapsuleShape2D" in pet_scene
      and "partial class SpiritPet : CharacterBody2D" in pet_cs
      and "CollisionLayer = GameDefs.LayerSpirit" in pet_cs
      and "MotionModeEnum.Floating" in pet_cs)
check("随从跟随：角色碰撞分层（地形 1 / 角色 4 / 幻灵 8）——主角被障碍与怪挡、不被随从挡",
      "public const uint LayerSolid = 1u" in follow_defs
      and "public const uint LayerActor = 4u" in follow_defs
      and "public const uint LayerSpirit = 8u" in follow_defs
      and "LayerSpiritTop" not in follow_defs and "LayerOneWay" not in follow_defs
      and "collision_layer = 4" in player_tscn   # 主角的碰撞层写在场景里（编辑器里显示的与运行时一致）
      and "collision_mask = 5" in player_tscn
      and "GameDefs.LayerSpirit" not in follow_master)
check("随从跟随：幻灵不参与物理碰撞（mask = 0，穿障碍穿怪），不再有头顶踩踏平台",
      "CollisionMask = 0;" in pet_cs and "collision_mask = 0" in pet_scene
      and "SpiritTop" not in pet_scene and "IBounceable" not in pet_cs)
check("随从跟随：随从不寻路不跳跃（平面不需要）——无重力 / 无落地判定 / 无寻路器",
      not (ROOT / "scripts" / "csharp" / "gameplay" / "SpiritPathfinder.cs").exists()
      and not any(x in follow_cs for x in ("Gravity", "IsOnFloor", "MoveAndSlide()", "JumpCount", "IStandableGrid")))
check("随从跟随：环绕落点（黄金角 + 半径按序号外扩）+ 圆分离保证互不重叠",
      "SlotOffset" in follow_cs and "2.39996f" in follow_cs
      and "SpiritRingRadius" in follow_cs and "SpiritRingRadius" in follow_defs and "SpiritRingStep" in follow_defs
      and "FixedSlots" not in follow_cs
      and "SeparateFrom" in follow_cs and "SpiritBodyWidth" in follow_cs and "SpiritPushMargin" in follow_cs)
check("随从跟随：参考 Boneraiser 的编队（黄金角个人落点 + 闲逛漂移 + 越远越快 + 死区停 + 呼吸）",
      "SpiritFollowCatchUp" in follow_cs and "SpiritFollowStopRadius" in follow_cs
      and "_wander" in follow_cs and "SpiritBobHeight" in follow_cs
      and "SpiritFollowAccel" in follow_cs
      and "ProcessPhysicsPriority" in follow_cs)
check("随从跟随：二维让路（主角前进通道内 → 让到侧后方；贴太近 → 径向退开）",
      "SpiritYieldLaneLength" in follow_cs and "SpiritYieldLaneHalfWidth" in follow_cs
      and "SpiritYieldBehind" in follow_cs and "SpiritAvoidRadius" in follow_cs
      and "SpiritYieldMinSpeed" in follow_cs and "ApplyYield" in follow_cs)
check("随从跟随：战斗位移愿望以字段注入被动叠加（让路优先），战斗逻辑不进跟随文件",
      "CombatWish" in follow_cs and "if (!yielding && CombatWish != Vector2.Zero)" in follow_cs)
check("随从跟随：掉队召回（超过 SpiritFollowTeleportDist 直接回落点）+ 夹回世界内",
      "SpiritFollowTeleportDist" in follow_cs and "SpiritFollowTeleportDist" in follow_defs
      and "SnapToTarget()" in follow_cs and "GameDefs.ClampToWorld(" in follow_cs)
check("随从跟随：实体队伍 = 本命 + RunRoster 成员，Main 挂组、选卡后同步",
      'name="SpiritFollowGroup" type="Node2D"' in follow_main
      and "SpiritFollowGroup.cs" in follow_main
      and "RunRoster" in group_cs and "Primary" in group_cs and "Followers" in group_cs
      and "GetNode<SpiritFollowGroup>" in spirit_root
      and "RefreshCompanions" in spirit_root and "RefreshCompanions" in follow_offer)
check("随从跟随：--follow-smoke 十条断言（数量/收敛/不重叠/追赶/让路/随从互不重叠/穿障碍/召回/层/碰撞体）",
      "FOLLOW_SMOKE_JSON_BEGIN" in group_cs
      and all(k in group_cs for k in ("fate_plus_roster", "converge_near_player", "never_overlap",
                                      "catch_up_when_far", "yield_no_block", "spirit_no_overlap",
                                      "follow_through_obstacle", "recall_when_lost",
                                      "actor_layers", "has_collision_body")))
check("灵兽跟随：实体 / 跟随文件不碰战斗字眼（近战与特殊技能结算都在 SpiritMeleeAttack；FATE-001 起技能内容由用户给出）",
      not any(k in pet_cs for k in ("Skill", "Attack", "Damage"))
      and not any(k in follow_cs for k in ("Skill", "Attack", "Damage"))
      and "Damage" not in spirit_root)


# ---------------------------------------------------------------- 7g. 随从近战攻击（MONSTER-001 追加，v0.0007）
attack_cs = cs("gameplay/SpiritMeleeAttack.cs")
soulfield_cs = cs("gameplay/SoulField.cs")
soulpick_cs = cs("gameplay/SoulPickup.cs")
soul_tscn = read(ROOT / "scenes" / "fx" / "soul_pickup.tscn")
check("随从近战：攻击是独立组件节点（pet 场景挂 MeleeAttack 于 Follow 之下，跟随行为文件零改动，7f 边界保持）",
      "SpiritMeleeAttack.cs" in pet_scene
      and 'name="MeleeAttack" type="Node" parent="Follow"' in pet_scene
      and all(k not in follow_cs for k in ("Skill", "Attack", "Damage"))
      and all(k not in pet_cs for k in ("Skill", "Attack", "Damage"))
      and "CombatWish" in follow_cs)   # 战斗位移叠加层在跟随文件内（被动字段，主动逻辑仍在组件）
check("随从近战：自动攻击最近怪（平方距离零分配 + 冷却 + 只选 Active + 伤害走 GameDefs + 迎击输出 CombatWish）",
      "SpiritAttackRange" in attack_cs and "DistanceSquaredTo" in attack_cs
      and "SpiritAttackCooldown" in attack_cs and "TakeDamage" in attack_cs
      and "SpiritAttackDamage" in attack_cs and "SpiritEngageRange" in attack_cs
      and "CombatWish" in attack_cs and "ComputeEngageOffset" in attack_cs)
check("随从近战：怪物有血量与死亡（TakeDamage 无敌叠加 + Died 信号 + 死亡停 AI 停接触伤害）",
      "MonsterHp" in monster_cs and "DiedEventHandler" in monster_cs
      and "TakeDamage" in monster_cs and "BeginDeath" in monster_cs
      and "Dead" in monster_cs)
check("随从近战：MonsterField 死亡链路（移出 Active → 掉魂魄 → 淡出回池）+ 随从攻击批量开关",
      "OnMonsterDied" in mfield_cs and "_souls?.SpawnAt" in mfield_cs
      and "MonsterDeathFadeTime" in mfield_cs and "SetMeleeEnabled" in group_cs
      and "MeleeAttack" in group_cs)
check("随从近战：魂魄拾取物对象池（预实例化 + 累计掉落计数 + 屏外回收）",
      "SoulPickupPoolSize" in soulfield_cs and "SpawnedCount" in soulfield_cs
      and "-10000" in soulfield_cs and "PushWarning" not in soulfield_cs)   # v0.0012 fix: a full ground no longer warns-and-drops, it merges
check("随从近战：魂魄场景（Area2D mask=LayerActor + coin.png + 圆形感应 + 只有玩家能捡）",
      (ROOT / "scenes" / "fx" / "soul_pickup.tscn").exists()
      and "SoulPickup.cs" in soul_tscn and "coin.png" in soul_tscn
      and "collision_mask = 4" in soul_tscn and "CircleShape2D" in soul_tscn
      and "body != _player" in soulpick_cs
      and "SoulPickupSize" in soulpick_cs and "SoulPickupSize" in defs
      and "_baseScale" in soulpick_cs)   # 贴图必须按高度归一化（coin.png 512px，漏了会铺满全屏）
check("随从近战：GameDefs 常量段齐全（怪血/死亡淡出/攻击伤害/范围/冷却/迎击范围/魂魄池/魂值）",
      all(k in defs for k in ("MonsterHp", "MonsterDeathFadeTime", "SpiritAttackDamage",
                              "SpiritAttackRange", "SpiritAttackCooldown",
                              "SpiritEngageRange", "SpiritEngageMaxOffset",
                              "SoulPickupPoolSize", "SoulPickupValue"))
      and "MonsterHp = 2" in defs and "SpiritAttackDamage = 2" in defs and "SoulPickupPoolSize = 64" in defs)
check("随从近战：--monster-smoke 六条断言（血量/死亡回池/掉魂/随从击杀/追击/拾取加魂）",
      all(k in mfield_cs for k in ("monster_hp_damage_ok", "monster_die_release_ok",
                                   "soul_drop_ok", "companion_attack_ok", "companion_engage_ok",
                                   "soul_pickup_ok"))
      and "SetMeleeEnabled(false)" in mfield_cs and "soulsSnapshot" in mfield_cs)
check("随从近战：拾取走 SaveGame.AddSouls（养成货币同一份）+ 冒烟快照还原",
      "SaveGame.AddSouls" in soulpick_cs and "SetSoulsForSmoke" in cs("gameplay/SaveGame.cs")
      and "souls_snapshot_restored" in mfield_cs)

# ---------------------------------------------------------------- 7d. 随从系统第 3 块（养成界面 + 存档）
save_cs = cs("gameplay/SaveGame.cs")
save_data_cs = cs("gameplay/SaveData.cs")
tree_cs = cs("gameplay/UpgradeTreeDef.cs")
tree_cat_cs = cs("gameplay/UpgradeCatalog.cs")
upgrade_cs = cs("ui/UpgradeScreen.cs")
upgrade_tscn = read(ROOT / "scenes" / "ui" / "UpgradeScreen.tscn")
start_scene = read(ROOT / "scenes" / "StartPage.tscn")
upgrades_dir = ROOT / "resources" / "upgrades"
tree_cards = {sid: read(upgrades_dir / f"{sid}.tres")
              for sid in ("zhulong", "taotie", "qiongqi")}
check("随从第3块：JSON 单槽存档（user:// + 版本字段 + 迁移），不用 Resource 存玩家数据",
      'SavePath = "user://shanhai_save.json"' in save_cs
      and "SaveVersion = 1" in save_cs
      and "public int Version { get; set; }" in save_data_cs
      and "JsonSerializer.Deserialize" in save_cs and "JsonSerializer.Serialize" in save_cs
      and "Migrate(" in save_cs and "autoload" not in pg.lower())
check("随从第3块：存档先校验余额再扣费（不会白加属性），写盘后丢缓存可重读验证",
      "if (Data.Souls < GameDefs.GrowthStepCost) return false;" in save_cs
      and "saveNow: false" in save_cs and "ResetCache()" in save_cs and "ResetToDefault()" in save_cs
      and "file.StoreString(json)" in save_cs
      and "TryUpgradeGrowth" in save_cs and "TryUpgradeNode" in save_cs)
check("随从第3块：局外成长四项（等级/血量/攻击/敏捷）各有基值/步长/上限，写进存档",
      all(f"GrowthBase{name}" in defs for name in ("Level", "Hp", "Attack", "Agility"))
      and all(f"GrowthStep{name}" in defs for name in ("Level", "Hp", "Attack", "Agility"))
      and "GrowthMaxStep" in defs and "public enum GrowthStat" in save_data_cs
      and all(f"public int {p} {{ get; set; }}" in save_data_cs for p in ("Level", "Hp", "Attack", "Agility")))
check("随从第3块：UpgradeTreeDef 是 [GlobalClass] Resource，平行数组存二叉树 + 合法校验",
      "[GlobalClass]" in tree_cs and "partial class UpgradeTreeDef : Resource" in tree_cs
      and all(f"public {typ}[] {p} {{ get; set; }}" in tree_cs
              for typ, p in (("string", "NodeIds"), ("string", "NodeNames"),
                             ("int", "NodeHpBonus"), ("int", "NodeCost"),
                             ("int", "NodeLeft"), ("int", "NodeRight")))
      and "IsValid(out string reason)" in tree_cs and "ParentOf(int index)" in tree_cs
      and "IsUnlocked(int index)" in tree_cs)
check("随从第3块：三本命各一张升级树卡，节点全加血量占位、结构互不相同且合法",
      all('script_class="UpgradeTreeDef"' in txt and f'SpiritId = "{sid}"' in txt
          and "NodeHpBonus = PackedInt32Array(" in txt and "NodeLeft = PackedInt32Array(" in txt
          and "NodeRight = PackedInt32Array(" in txt for sid, txt in tree_cards.items())
      and len(set(txt.split("NodeHpBonus =")[1].split("\n")[0] for txt in tree_cards.values())) == 3
      and "NodeDamage" not in tree_cs and "NodeSkill" not in tree_cs)
check("随从第3块：UpgradeCatalog 扫目录自动发现（加卡零代码）+ 缺卡代码兜底 + 重复告警",
      "public static class UpgradeCatalog" in tree_cat_cs
      and 'TreesDir = "res://resources/upgrades"' in tree_cat_cs
      and "DirAccess.Open" in tree_cat_cs and "ListDirBegin" in tree_cat_cs
      and "CreateFallback" in tree_cat_cs and "重复 SpiritId" in tree_cat_cs)
check("随从第3块：升级界面场景存在（标题/魂魄/页签/双面板/返回），脚本三本命页签+树+养成+冒烟齐全",
      (ROOT / "scenes" / "ui" / "UpgradeScreen.tscn").exists()
      and 'text = "养成"' in upgrade_tscn
      and '"Souls" type="Label"' in upgrade_tscn
      and '"Tabs" type="HBoxContainer"' in upgrade_tscn
      and '"HeroPanel" type="VBoxContainer"' in upgrade_tscn
      and '"GrowthPanel" type="VBoxContainer"' in upgrade_tscn
      and '"Back" type="Button"' in upgrade_tscn
      and "UpgradeScreen.cs" in upgrade_tscn
      and "SpiritCatalog.All" in upgrade_cs and "UpgradeCatalog.Tree" in upgrade_cs
      and "Enum.GetValues<GrowthStat>()" in upgrade_cs
      and "GrowthStat.Level" in upgrade_cs
      and "UPGRADE_SMOKE_JSON_BEGIN" in upgrade_cs
      and all(k in upgrade_cs for k in ("hero_node_upgrade_ok", "growth_upgrade_ok", "save_roundtrip_ok")))
check("随从第3块：开始页新增养成入口，Help 只校验节点存在（文案用户自管，不锁死）",
      '"Upgrade" type="Button"' in start_scene
      and '"Help" type="Label"' in start_scene
      and "res://scenes/ui/UpgradeScreen.tscn" in start_cs
      and "OnUpgrade" in start_cs and '"Upgrade"' in start_cs)
check("随从第3块：GameRoot 冒烟新增存档/升级树断言与证据",
      '"save_loaded_ok"' in spirit_root and '"upgrade_trees_ok"' in spirit_root
      and all(k in spirit_root for k in ("save_souls", "save_version",
                                          "upgrade_tree_ids", "upgrade_tree_nodes")))
check("随从第3块：只在局外生效——界面无局内跟随/战斗逻辑，技能仍未实现",
      not any(k in upgrade_cs for k in ("_PhysicsProcess", "Velocity", "Attack("))
      and "Skill" not in upgrade_cs)

# ---------------------------------------------------------------- 7e. PAUSE-001 局内暂停菜单（小插曲）
pause_cs = cs("ui/PauseMenu.cs")
pause_tscn = read(ROOT / "scenes" / "ui" / "PauseMenu.tscn")
main_tscn = read(ROOT / "scenes" / "Main.tscn")
check("暂停菜单：场景由 tscn 摆版式并挂进 Main（CanvasLayer + 遮罩 + 继续/设置/退出）",
      (ROOT / "scenes" / "ui" / "PauseMenu.tscn").exists()
      and 'res://scenes/ui/PauseMenu.tscn' in main_tscn
      and 'name="PauseLayer" type="CanvasLayer"' in pause_tscn
      and 'name="Dim" type="ColorRect"' in pause_tscn
      and all(f'text = "{t}"' in pause_tscn for t in ("继续", "设置", "退出", "返回")))
check("暂停菜单：ProcessMode=Always 才能在暂停时继续收 UI 输入",
      "process_mode = 3" in pause_tscn
      and "ProcessMode = ProcessModeEnum.Always" in pause_cs)
check("暂停菜单：pause action（Input Map：ESC + 手柄 Start）走 _UnhandledInput，不抢 UI 导航；游戏逻辑不认原始按键码",
      "public override void _UnhandledInput" in pause_cs
      and '@event.IsActionPressed(PauseAction)' in pause_cs and 'StringName PauseAction = new("pause")' in pause_cs
      and "Key.Escape" not in pause_cs and "JoyButton.Start" not in pause_cs and _action_events("pause").count("Object(InputEvent") == 2
      and "SetInputAsHandled" in pause_cs
      and "InputMap." not in pause_cs and '"_input"' not in pause_cs)
check("暂停菜单：继续=恢复 / 退出=回开始页（不关窗）/ 设置=占位页不越界",
      "GetTree().Paused = false" in pause_cs
      and 'StartScenePath = "res://scenes/StartPage.tscn"' in pause_cs
      and ("ChangeSceneToFile(StartScenePath)" in pause_cs or "InkTransition.ChangeScene(this, StartScenePath" in pause_cs)
      and "GetTree().Quit()" not in pause_cs
      and "设置项后续补充。" in pause_tscn)
check("暂停菜单：按钮焦点环 + 打开抓焦点 + 独立冒烟九项断言（含真 ESC 事件过滤）",
      "FocusNeighborTop" in pause_cs and "FocusNeighborBottom" in pause_cs
      and "GrabFocus" in pause_cs and "PAUSE_SMOKE_JSON_BEGIN" in pause_cs
      and all(k in pause_cs for k in ("initial_hidden", "esc_open", "settings_page",
                                      "settings_back", "resume", "esc_toggle",
                                      "esc_event_filter", "focus_ready", "quit_to_start_target")))
check("暂停菜单：近全屏版式——MarginContainer 四边 24px，面板与右栏随视口拉伸",
      'name="Center" type="MarginContainer"' in pause_tscn
      and all(f"theme_override_constants/margin_{edge} = 24" in pause_tscn
              for edge in ("left", "top", "right", "bottom"))
      and "custom_minimum_size = Vector2(960, 480)" not in pause_tscn
      and 'name="Right" type="PanelContainer"' in pause_tscn
      and "near_fullscreen" in pause_cs
      and "theme_override_constants/margin_left" in pause_cs
      and "SizeFlags.ExpandFill" in pause_cs)

# ---------------------------------------------------------------- 7f. RUN-ROSTER 局内随从界面（第四块 UI）
roster_cs = cs("gameplay/RunRoster.cs")
offer_cs = cs("ui/CompanionOffer.cs")
offer_tscn = read(ROOT / "scenes" / "ui" / "CompanionOffer.tscn")
hud_cs = cs("ui/CompanionHud.cs")
hud_tscn = read(ROOT / "scenes" / "ui" / "CompanionHud.tscn")
check("局内灵兽（FATE-001）：队伍 6 格、本命占第一格；同名 N 两只合成升档并连锁到 SSR；不写存档",
      "public const int MaxSlots = 6" in roster_cs
      and "public IReadOnlyList<RunCompanion> Members" in roster_cs
      and "public void SetFate(string id)" in roster_cs
      and "private RunCompanion Collapse(RunCompanion member)" in roster_cs
      and "while (member.Rarity < BeastRarity.SSR)" in roster_cs
      and "if (_members.IndexOf(twin) < _members.IndexOf(member)) (twin, member) = (member, twin);" in roster_cs
      and "_members.Add(new RunCompanion(id))" in roster_cs
      and "SaveGame" not in roster_cs and "user://" not in roster_cs)
check("局内灵兽：三选一卡片 = 名字 + 稀有度 N + 合成 / 新灵兽 / 满队提示；满队不消耗三选一；保底抽卡",
      "灵兽·甲" in cs("gameplay/BeastCatalog.cs") and "稀有度 N" in offer_cs and "offer_full" in offer_cs
      and "if (!ok) return;" in offer_cs and ".PickOffer(OfferRng)" in offer_cs
      and "public string[] PickOffer(Random rng)" in roster_cs
      and not any(k in roster_cs for k in ("Skill", "Attack", "Damage", "Experience"))
      and not any(k in offer_cs for k in ("SkillDef", "NodeSkill", "Attack(")))
check("局内随从：三选一弹窗场景（3 卡 + 暂停 + 占位提示）由 Main 挂载",
      (ROOT / "scenes" / "ui" / "CompanionOffer.tscn").exists()
      and 'res://scenes/ui/CompanionOffer.tscn' in main_tscn
      and 'name="OfferLayer" type="CanvasLayer"' in offer_tscn
      and all(f'name="Card{i}" type="Button"' in offer_tscn for i in range(3))
      and "process_mode = 3" in offer_tscn
      and "GetTree().Paused = true" in offer_cs and "GetTree().Paused = false" in offer_cs)
check("局内随从：模拟升级调试按钮挂进 HUD（替代未做的战斗升级条件）",
      (ROOT / "scenes" / "ui" / "CompanionHud.tscn").exists()
      and 'res://scenes/ui/CompanionHud.tscn' in main_tscn
      and 'text = "调试：模拟升级"' in hud_tscn
      and "CompanionOffer" in hud_cs)
check("局内随从：ESC 双栏——左窄继续/设置/退出，右大队伍列表",
      'name="Columns" type="HBoxContainer"' in pause_tscn
      and 'name="Left" type="VBoxContainer"' in pause_tscn
      and 'name="Right" type="PanelContainer"' in pause_tscn
      and 'text = "当前队伍（当局临时）"' in pause_tscn
      and 'name="RosterRows" type="VBoxContainer"' in pause_tscn
      and "RefreshRoster" in pause_cs and "RunRoster.MaxSlots" in pause_cs)
check("局内随从：GameRoot 持有当局队伍、每次开局清空，不混进存档",
      "public RunRoster Companions { get; } = new();" in root_cs
      and "Companions.Clear()" in root_cs
      and "Companions" not in save_cs)
check("局内随从：两个独立冒烟（三选一领取/合成 + 双栏队伍三态）",
      "OFFER_SMOKE_JSON_BEGIN" in offer_cs
      and all(k in offer_cs for k in ("offer_open_pauses", "three_placeholder_cards",
                                      "pick_new_joins", "pick_same_merges"))
      and all(k in pause_cs for k in ("roster_panel", "roster_join", "roster_merge",
                                      "esc_blocked_by_offer"))
      and "offer.IsOpen" in pause_cs and "public void Cancel()" in offer_cs)

# ---------------------------------------------------------------- 8. 版本一致
# README 由用户自己维护（2026-11-16 用户明确「最外层 README 我来写，你不用动」），
# 故版本一致性只以 project.godot / overview / 自检脚本本体为准，不再检查 README 文本。
# 注：原「README 记录找回路径（5978a58 / docs/archive/v0.003）」检查已移除——
# 远程提交 40c9ce1 简化了 README 更新说明并删掉 History 行，用户拍板按远程 README 为准，
# 故不再要求 README 保留找回路径；归档事实仍在 docs/overview-v0.003.md 中记录。
overview = read(DOCS / "overview-v0.003.md")
# 不只验「文件存在」：旧战斗版 overview 也曾存在，必须验内容确实是 0.0003 回退后基线。
check("overview 全景文档反映 0.0003 回退后基线（非旧战斗版）",
      bool(overview)
      and "0.0003 回退后基线" in overview
      and "ShanhaiSpiritsSurvivors" in overview
      and "PlaneField" in overview
      and "PLANE-001" in overview
      and "无静态状态类" in overview
      and "两个工程是什么关系" not in overview
      and "灵韵 → 唤灵三分支" not in overview)
check("旧文档已归档", (DOCS / "archive" / "v0.003" / "refactor-v0.003.md").exists())

# ---------------------------------------------------------------- 9. 工程元配置
# 本机 core.autocrlf=true 曾让 .tscn / .cs 在工作区出现 CRLF 与 LF 混用，
# git 还会反复告警 "LF will be replaced by CRLF"。规则见 .gitattributes。
ga = read(ROOT / ".gitattributes")
check(".gitattributes 存在且统一 LF 行尾",
      bool(ga) and "* text=auto eol=lf" in ga and "*.tscn text eol=lf" in ga)
check(".gitattributes 把图片标为二进制（不参与行尾转换）", "*.png binary" in ga)
text_exts = {".cs", ".tscn", ".tres", ".godot", ".cfg", ".import", ".uid",
             ".py", ".json", ".md", ".txt", ".csproj", ".gd", ".gdshader"}
crlf_files = []
for p in ROOT.rglob("*"):
    if not p.is_file() or any(s in p.parts for s in (".git", ".godot", "bin", "obj")):
        continue
    if p.suffix not in text_exts and p.name not in (".gitattributes", ".gitignore", ".gdignore"):
        continue
    if b"\r\n" in p.read_bytes():
        crlf_files.append(str(p.relative_to(ROOT)))
check("工作区文本文件无 CRLF 残留", not crlf_files, ",".join(crlf_files[:3]))

# ---------------------------------------------------------------- RUN-LEVEL 局内等级（v0.0011 内，未升版）
monster_field_cs = cs("gameplay/MonsterField.cs")
level_cs = cs("gameplay/RunLevel.cs")
root_level_cs = cs("core/GameRoot.Level.cs")
check("局内等级：GameDefs 常量齐全（每杀经验 / 曲线起点 / 步长 / 等级上限）",
      all(x in defs for x in ("LevelXpPerKill = 1", "LevelXpBase = 25", "LevelXpStep = 15", "LevelMax = 30")))
check("局内等级：RunLevel 纯 C# 数值类——曲线 Base + (L−1)×Step、逐级结算、满级封顶、不写存档",
      "GameDefs.LevelXpBase + (Level - 1) * GameDefs.LevelXpStep" in level_cs
      and "while (!IsMax && Xp >= XpToNext)" in level_cs and "public bool IsMax" in level_cs
      and "SaveGame" not in level_cs and "class RunLevel" in level_cs and ": GameObject" not in level_cs)
check("局内等级：经验唯一入口 = 怪物池的 MonsterKilled 信号（信号向上），DissolveAll 消散不发",
      "MonsterKilledEventHandler(Vector2 pos)" in monster_field_cs
      and "_monsterField.MonsterKilled += OnMonsterKilled;" in root_cs
      and "EmitSignal(SignalName.MonsterKilled" in monster_field_cs
      and monster_field_cs.index("EmitSignal(SignalName.MonsterKilled") > monster_field_cs.index("private void OnMonsterDied")
      and "monsters.KillForSmoke(m);" in root_level_cs and "TakeDamage" not in root_level_cs
      and "AddXp(GameDefs.LevelXpPerKill" in root_level_cs
      and root_level_cs.count("AddXp(") == 2)   # 一处结算、一处纯数值曲线自检；别处不许再发经验
check("局内等级：经验与魂魄两套——等级文件不碰魂魄，魂魄仍只有拾取才入账",
      "AddSouls" not in root_level_cs and "_soulField" not in root_level_cs
      and "level_souls_separate_ok" in root_level_cs and "level_dissolve_no_xp_ok" in root_level_cs)
check("局内等级：升级复用随从三选一（弹窗 Closed 信号回到根节点），连升排队、死亡 / 胜利时丢弃",
      "ClosedEventHandler(bool picked)" in cs("ui/CompanionOffer.cs")
      and "_companionOffer.Closed += OnOfferClosed;" in root_cs
      and "private void OnOfferClosed(bool picked) => TryOpenLevelOffer();" in root_level_cs
      and "if (_pendingLevelOffers <= 0 || _companionOffer.IsOpen) return;" in root_level_cs
      and "DropPendingLevelOffers();" in root_cs and "NightDirector.Phase.RunWon) return;" in root_level_cs)
check("局内等级：每局从 1 级 0 经验开始，不写存档",
      "ResetLevelState();" in root_cs and "public void Reset()" in level_cs
      and "SaveGame" not in root_level_cs.replace("SaveGame.Data.Souls", "").replace("SaveGame.SetSoulsForSmoke", "")
      and "_level.Reset();" in root_level_cs)
check("局内等级：HUD 节点在 Hud.tscn 的血条下方（TopLeft 竖排容器：HpPanel → LevelPanel），只在经验变化时重绘",
      game_hud_tscn.index('name="HpPanel"') < game_hud_tscn.index('name="LevelPanel"')
      and 'name="LevelPanel" type="PanelContainer"' in game_hud_tscn
      and "new Label" not in root_level_cs and "new PanelContainer" not in root_level_cs
      and "new ProgressBar" not in root_level_cs and "new CanvasLayer" not in root_level_cs
      and 'Root/TopLeft/LevelPanel/LevelBox/XpBar' in root_level_cs and "UiSkin.StyleBar(_xpBar, UiSkin.Blue);" in root_level_cs
      and "if (text != _lastLevelText)" in root_level_cs
      and "_PhysicsProcess" not in root_level_cs and "_Process" not in root_level_cs)
check("局内等级：会杀怪的旧冒烟关掉升级弹窗（否则暂停打断它们的时序）",
      all("DismissLevelOffersForSmoke = true;" in c
          for c in (monster_field_cs, cs("gameplay/NightDirector.cs"), map_smoke_cs)))
check("局内等级：--level-smoke 十一条断言（初始 / 击杀经验 / 魂魄分离 / 升级弹窗 / HUD / 关闭 / 三级 / 排队 / 接弹 / 消散无经验 / 曲线）",
      "LEVEL_SMOKE_JSON_BEGIN" in root_level_cs
      and 'SmokeFlags.Has("--level-smoke")' in root_cs
      and all(k in root_level_cs for k in ("level_reset_ok", "level_kill_xp_ok", "level_souls_separate_ok",
                                           "level_up_opens_offer_ok", "level_hud_ok", "level_offer_close_ok",
                                           "level_third_ok", "level_queue_ok", "level_queue_reopen_ok",
                                           "level_dissolve_no_xp_ok", "level_curve_ok")))

# ---------------------------------------------------------------- FEEL-001 手感与反馈（v0.0012）
feel_cs = cs("core/GameRoot.Feel.cs")
marker_cs = cs("gameplay/SpawnMarker.cs")
inputdevice_cs = cs("core/InputDevice.cs")
pause_cs = cs("ui/PauseMenu.cs")
check("手感：GameDefs 常量齐全（预警叉 / 宝箱回血 / 篝火提示 / 受击 / 死亡粒子）",
      all(k in defs for k in ("MonsterSpawnWarnTime", "WarnBlinkRate", "WarnMarkerSize", "WarnTint",
                              "ChestHealChance", "ChestHealAmount", "CampfirePromptOffset",
                              "PromptKeyInteract", "PromptPadInteract", "PlayerHitShakeTime",
                              "PlayerHitShakeStrength", "PlayerHitFlashTime", "HurtFlashTint", "MasterHurtTint",
                              "MonsterDeathBurstCount", "MonsterDeathBurstLife", "MonsterDeathBurstTint")))
check("战斗平衡：第1波15只、平方递增到第20波372只；怪血逐波增加；玩家8血、随从伤害2；5秒波间休整",
      all(x in defs for x in ("MonsterPoolSize = 160", "MonsterMaxActive = 128",
                              "InitialMonstersPerWave = 12", "MonstersPerWaveLinear = 3",
                              "MonstersPerWaveQuadraticDivisor = 4", "wave * MonstersPerWaveLinear",
                              "MonsterHpForWave(int wave)", "MonsterHp = 2", "MasterMaxHp = 8",
                              "SpiritAttackDamage = 2", "WaveBreatherTime = 5.0", "SoulPickupPoolSize = 64"))
      and all(x in night_cs for x in ("GameDefs.WaveSpawnInterval(Wave)",
                                      "WaveCount => GameDefs.MonstersForWave(Wave)", "SpawnedInWave >= WaveCount"))
      and "GameDefs.MonsterHpForWave(wave)" in monster_cs)
check("刷怪预警：波次刷怪一律走 SpawnWarned（先出叉，SpawnWarnTime 秒后才生成；默认值取 GameDefs，检查器可调）",
      "_monsters.SpawnWarned(" in night_cs and "SpawnWarned(" in mfield_cs
      and "marker, SpawnWarnTime" in mfield_cs
      and "[Export] public float SpawnWarnTime { get; set; } = GameDefs.MonsterSpawnWarnTime;" in mfield_cs
      and "if (SpawnAt(marker.GlobalPosition, kind) != null)" in mfield_cs)
check("刷怪预警：清场与场上上限都把还没变成怪的预警算进去（不会提前判清波 / 超上限）；天亮与重开会收掉预警",
      "_monsters.Active.Count == 0 && _monsters.PendingCount == 0" in night_cs
      and "GameDefs.MonsterMaxActive - _monsters.Active.Count - _monsters.PendingCount" in night_cs
      and mfield_cs.count("CancelPending();") == 2)
check("刷怪预警：预警叉来自场景 spawn_marker.tscn、启动期按怪池等量实例化，闪烁只改 Modulate，外观程序化零 PNG",
      "markerScene.Instantiate<SpawnMarker>()" in mfield_cs and "new SpawnMarker" not in mfield_cs
      and "res://scripts/csharp/gameplay/SpawnMarker.cs" in marker_tscn and "Instantiate(" not in marker_cs
      and "Mathf.Sin(_clock * BlinkRate)" in marker_cs
      and "[Export] public float BlinkRate { get; set; } = GameDefs.WarnBlinkRate;" in marker_cs
      and marker_cs.count("DrawLine(") == 2 and ".png" not in marker_cs)
check("宝箱：随机给魂魄或回血（概率 / 回血量是导出属性，默认值取 GameDefs），满血开到回血改给魂魄；仍只有玩家能开",
      "GD.Randf() < HealChance" in chest_cs and "player.Heal(HealAmount)" in chest_cs
      and "[Export] public float HealChance { get; set; } = GameDefs.ChestHealChance;" in chest_cs
      and "[Export] public int HealAmount { get; set; } = GameDefs.ChestHealAmount;" in chest_cs
      and "res://scripts/csharp/gameplay/MapChest.cs" in chest_tscn and "chest.png" in chest_tscn
      and "player.Hp >= GameDefs.MasterMaxHp) reward = ChestReward.Souls" in chest_cs
      and "body is not Master" in chest_cs)
check("篝火提示：在篝火旁显示按键提示，文字按最近使用的设备在 E / A 之间切换，点燃后说明变成祈祷",
      "PromptVisible" in campfire_cs and "InputDevice.InteractPrompt" in campfire_cs
      and "GameDefs.CampfirePromptOffset" in campfire_cs and "UpdatePrompt(_playerInZone)" in campfire_cs
      and 'Localization.T("campfire_pray_hint")' in campfire_cs and 'Localization.T("campfire_ignite_hint")' in campfire_cs)
check("手柄：设备识别没有事件、没有总线（纯静态状态，由 GameRoot._Input 喂原始输入）",
      "public static bool UsingPad" in inputdevice_cs and " event " not in inputdevice_cs
      and "Action<" not in inputdevice_cs and "delegate" not in inputdevice_cs
      and "public override void _Input(InputEvent @event) => InputDevice.Note(@event);" in root_cs
      and _action_events("pause").count("Object(InputEventJoypadButton") == 1)
check("主角受击：掉血才触发（回血不触发）；震屏只改相机 Offset、私有随机源逐帧零分配；主角染红闪烁在 Master",
      "if (newHp < _lastHp) PlayHurtFx();" in root_cs and "_camera.Offset" in root_cs
      and "_camera.Offset = Vector2.Zero;" in root_cs and "Random _shakeRandom" in root_cs
      and "RandRange" not in root_cs and "GameDefs.MasterHurtTint" in master_cs)
check("怪物死亡特效：一次性 GPU 粒子发射器写在 monster_shambler.tscn 的 DeathBurst 节点（随池复用，编辑器可调），死亡瞬间 Restart，复活时停",
      'type="GPUParticles2D"' in monster_tscn and "one_shot = true" in monster_tscn and "visibility_rect" in monster_tscn
      and '_burst = GetNodeOrNull<GpuParticles2D>("DeathBurst");' in monster_cs
      and "AddChild" not in monster_cs.replace("AddChild(monster)", "")   # 不在代码里造节点
      and "amount = 10" in monster_tscn and "_burst.Restart();" in monster_cs
      and "_burst.Emitting = false;" in monster_cs)
check("YOU DIED：死亡不再定时自动跳走——压暗 + 暂停 + 晚 DeathConfirmDelay 秒出现确认按钮并拿焦点，确认后解除暂停回开始页（界面在 DeathScreen.tscn）",
      'text = "YOU DIED"' in death_tscn and "ShowDeathScreen();" in root_cs
      and "res://scenes/ui/DeathScreen.tscn" in main_tscn and "res://scenes/ui/Hud.tscn" in main_tscn
      and "tree.CreateTimer(GameDefs.DeathRestartDelay).Timeout += () =>" not in root_cs
      and "process_mode = 3" in death_tscn and "layer = 20" in death_tscn   # 盖在暂停菜单（10）之上；暂停期间仍响应
      and "Tween.TweenPauseMode.Process" in feel_cs
      and "[Export] public float DeathConfirmDelay { get; set; } = GameDefs.DeathRestartDelay;" in feel_cs
      and "_deathButton.GrabFocus();" in feel_cs
      and "GetTree().Paused = false;" in feel_cs
      and ("GetTree().ChangeSceneToFile(StartScenePath);" in feel_cs
           or "InkTransition.ChangeScene(this, StartScenePath" in feel_cs))
check("手感：--feel-smoke 十七条断言（预警×4 / 宝箱×2 / 篝火提示×2 / 受击×2 / 死亡粒子 / 天亮掉落 / 魂魄池满 / YOU DIED×2）",
      "FEEL_SMOKE_JSON_BEGIN" in feel_cs and 'SmokeFlags.Has("--feel-smoke")' in root_cs
      and all(k in feel_cs for k in ("feel_spawn_warn_ok", "feel_spawn_warn_blinks_ok", "feel_spawn_after_warn_ok",
                                     "feel_spawn_warn_cancel_ok", "feel_chest_heals_ok", "feel_chest_full_hp_gives_souls_ok",
                                     "feel_campfire_prompt_ok", "feel_campfire_prompt_pad_ok", "feel_campfire_prompt_far_ok",
                                     "feel_player_hit_fx_ok", "feel_heal_no_hit_fx_ok", "feel_monster_death_burst_ok",
                                     "feel_dawn_drops_ok", "feel_soul_overflow_ok", "feel_sprite_scale_ok",
                                     "feel_you_died_ok", "feel_you_died_confirm_ok")))
check("魂魄不掉落丢失：地上魂魄满了就并入最早的一枚（价值 +1），拾取按价值入账；不再有「池耗尽、丢弃」",
      "_groundOrder[0].AddValue(GameDefs.SoulPickupValue);" in soulfield_cs
      and "_groundOrder.Add(soul);" in soulfield_cs and "_groundOrder.Remove(soul);" in soulfield_cs
      and "public void AddValue(int amount)" in soulpick_cs and "SaveGame.AddSouls(Value);" in soulpick_cs
      and "Value = GameDefs.SoulPickupValue;" in soulpick_cs)
check("贴图大小以场景为准：怪 / 随从的缩小写在 .tscn 的 Sprite2D.scale 里（编辑器里看到的就是游戏里的大小，碰撞体可以直接围着画），代码不再按贴图尺寸缩放",
      'scale = Vector2(0.001758, 0.001758)' in monster_tscn and 'scale = Vector2(0.001969, 0.001969)' in pet_scene
      and "MonsterSize.Y /" not in monster_cs and "_baseSpriteScale = _sprite.Scale;" in monster_cs
      and "_worldHeight" not in pet_cs and "tex != null && displayHeight > 0f" in pet_cs)
check("怪的碰撞圆以场景文件为准：Monster 从 monster_shambler.tscn 读半径，刷怪避让与夹边界跟着走（编辑器里调了就生效）",
      "public float BodyRadius" in monster_cs   # 实例属性，不是静态可变状态
      and "case CircleShape2D circle:" in monster_cs and "case CapsuleShape2D capsule:" in monster_cs
      and "GameDefs.ClampToWorld(GlobalPosition, BodyRadius);" in monster_cs
      and "float body = BodyRadius;" in mfield_cs)
check("冒烟适配：会杀怪的冒烟（怪物 / 夜晚 / 地图 / 手感）都关掉升级弹窗；地图冒烟固定宝箱给魂魄",
      "DismissLevelOffersForSmoke = true;" in feel_cs
      and "if (DismissLevelOffersForSmoke) return;" in root_level_cs   # 不弹也不排队
      and "ForceChestRewardForSmoke(MapChest.ChestReward.Souls)" in map_smoke_cs)

# ---------------------------------------------------------------- 输出
# ---------------------------------------------------------------- 编辑器可操作（GodotPrompter 对齐，v0.0012 内）
user_choice = "用户 2026-12-13 选定「分两类」：手感类数值用 [Export] 暴露到检查器；玩法规则类留在 GameDefs；可视节点放进场景文件"
all_game_code = "\n".join(cs(f"{d}/{n}") for d in ("gameplay", "core", "ui") for n in glob_names(d, "*.cs"))
check("编辑器可操作：可视节点所在的六个场景文件齐全（篝火 / 效果区 / 宝箱 / 预警叉 / HUD / YOU DIED）" + "；" + user_choice,
      all(ROOT.joinpath("scenes", *parts).exists() for parts in (("gameplay", "campfire.tscn"), ("gameplay", "map_zone.tscn"),
                                                            ("gameplay", "map_chest.tscn"), ("gameplay", "spawn_marker.tscn"),
                                                            ("ui", "Hud.tscn"), ("ui", "DeathScreen.tscn"))))
check("编辑器可操作：Main.tscn 实例化 campfire.tscn / Hud.tscn / DeathScreen.tscn，篝火的按键提示用节点引用指到 HUD",
      'instance=ExtResource("12_campfire")' in main_tscn and 'instance=ExtResource("13_hud")' in main_tscn
      and 'instance=ExtResource("14_death")' in main_tscn
      and 'PromptRoot = NodePath("../Hud/Root/PromptRoot")' in main_tscn
      and main_tscn.index('name="Hud"') < main_tscn.index('name="Campfire"'))   # 被引用的节点要先于引用者创建
check("编辑器可操作：效果区 / 宝箱 / 预警叉从各自的场景实例化进对象池（加载期 Instantiate，游玩中零生成）",
      'ZoneScenePath = "res://scenes/gameplay/map_zone.tscn"' in zones_cs and "zoneScene.Instantiate<MapZone>()" in zones_cs
      and 'ChestScenePath = "res://scenes/gameplay/map_chest.tscn"' in zones_cs and "chestScene.Instantiate<MapChest>()" in zones_cs
      and "new MapZone" not in plane_all and "new MapChest" not in plane_all)
check("编辑器可操作：界面与粒子不再在代码里 new（Label / Button / ColorRect / PanelContainer / 粒子发射器 / 篝火感应区）",
      all(x not in all_game_code for x in ("new Label(", "new Button(", "new ColorRect(", "new PanelContainer(",
                                            "new VBoxContainer(", "new CenterContainer(",
                                            "new GpuParticles2D", "new CpuParticles2D", "new GPUParticles2D"))
      and "new Area2D" not in campfire_cs and "new CanvasLayer" not in root_cs)
check("编辑器可操作：手感类数值是 [Export] 属性且默认值取 GameDefs（唯一来源不变）——预警时长 / 刷怪距离 / 震屏 / 红闪 / 确认延迟 / 提示偏移 / 闪烁",
      all(x in (mfield_cs + feel_cs + campfire_cs + marker_cs) for x in (
          "[Export] public float SpawnWarnTime { get; set; } = GameDefs.MonsterSpawnWarnTime;",
          "[Export] public float SpawnMinDist { get; set; } = GameDefs.MonsterSpawnMinDist;",
          "[Export] public float SpawnMaxDist { get; set; } = GameDefs.MonsterSpawnMaxDist;",
          "[Export] public float HitShakeTime { get; set; } = GameDefs.PlayerHitShakeTime;",
          "[Export] public float HitShakeStrength { get; set; } = GameDefs.PlayerHitShakeStrength;",
          "[Export] public float HitFlashTime { get; set; } = GameDefs.PlayerHitFlashTime;",
          "[Export] public Vector2 PromptOffset { get; set; } = GameDefs.CampfirePromptOffset;",
          "[Export] public float BlinkRate { get; set; } = GameDefs.WarnBlinkRate;")))
check("编辑器可操作：玩法规则类数值仍在 GameDefs（血量 / 伤害 / 波次 / 经验曲线 / 存档），没有变成导出属性",
      all(x in defs for x in ("MasterMaxHp = 8", "MonsterContactDamage = 1", "NightWaveTotal = 20", "InitialMonstersPerWave = 12",
                              "LevelXpPerKill = 1", "LevelXpBase = 25", "GrowthStepCost = 50"))
      and not any(x in all_game_code for x in ("[Export] public int MaxHp", "[Export] public int ContactDamage",
                                                "[Export] public int WaveTotal", "[Export] public int XpPerKill")))
check("编辑器可操作：HUD 用容器与锚点排版（Root 全屏锚点；左上竖排容器装血条与等级；顶部居中锚点装昼夜文案），不再逐个写死像素坐标",
      'anchors_preset = 15' in game_hud_tscn and 'type="VBoxContainer" parent="Root"' in game_hud_tscn
      and 'anchors_preset = 10' in game_hud_tscn and 'anchors_preset = 5' in game_hud_tscn
      and "SetAnchorsPreset" not in root_cs and "SetAnchorsPreset" not in feel_cs)
check("编辑器可操作：HUD 上的界面节点都不挡鼠标，YOU DIED 的压暗层挡鼠标（防误点到底下的游戏）",
      game_hud_tscn.count("mouse_filter = 2") >= 14 and "mouse_filter = 0" not in game_hud_tscn
      and 'name="Dim" type="ColorRect"' in death_tscn and death_tscn.count("mouse_filter = 0") == 2)
check("编辑器可操作：全局引用有始有终——GameRoot.Instance 离开场景树时置空，不再指向已释放的节点",
      "public override void _ExitTree()" in root_cs and "if (Instance == this) Instance = null;" in root_cs)
check("对象池：MonsterField.Release 有「已回池就不再收」的防护（淡出结束的定时器晚到一步时，不会把刚复用的实例收走）",
      "if (!monster.Active) return;" in mfield_cs)

# ------------------------------------------------- 16. v0.0014 六种山海经小怪
monster_skills_cs = cs("gameplay/Monster.Skills.cs")
fire_zone_cs = cs("gameplay/FireZone.cs")
fire_field_cs = cs("gameplay/FireZoneField.cs")
fire_zone_tscn = read(ROOT / "scenes" / "gameplay" / "fire_zone.tscn")
check("新怪·六 kind 常量与解锁波次齐全（狰6/钦原8/毕方10/孟极12/足訾14/诸犍16）",
      all(x in defs for x in ("ZhengFirstWave = 6", "QinyuanFirstWave = 8", "BifangFirstWave = 10",
                              "MengjiFirstWave = 12", "ZiyuFirstWave = 14", "ZhujianFirstWave = 16"))
      and all(x in mfield_cs for x in ("ZhengKind = 4", "QinyuanKind = 5", "BifangKind = 6",
                                       "MengjiKind = 7", "ZiyuKind = 8", "ZhujianKind = 9")))
check("新怪·刷怪配比按 FirstWave 逐步解锁（AvailableKinds 累计 10 种；KindPattern 含全部）",
      "public static int AvailableKinds(int wave)" in mfield_cs
      and mfield_cs.count("if (wave >= GameDefs.") == 9
      and all(x in mfield_cs for x in ("ZhengKind = 4", "QinyuanKind = 5", "BifangKind = 6",
                                       "MengjiKind = 7", "ZiyuKind = 8", "ZhujianKind = 9"))
      and "ZhengKind, QinyuanKind, BifangKind, MengjiKind, ZiyuKind, ZhujianKind" in mfield_cs)
check("新怪·狰/孟极用 enum 状态机（蓄力→冲刺 / 潜伏→扑出），技能分片与移动钩子接上",
      "enum SpecialPhase" in monster_all and "TrySpecial" in monster_all
      and "specialMoves = !blind && TrySpecial(" in monster_all
      and "case MonsterField.ZhengKind" in monster_skills_cs
      and "case MonsterField.MengjiKind" in monster_skills_cs
      and "DashChargeTime" in monster_skills_cs and "LurkTriggerRange" in monster_skills_cs)
check("新怪·钦原毒 DoT 与足訾辅助：Master 独立毒计时绕无敌帧，足訾不造成接触伤害",
      all(x in defs for x in ("PoisonDuration", "PoisonTickInterval", "PoisonDamage"))
      and "public void ApplyPoison(float duration)" in master_cs
      and "private void TickPoison(float dt)" in master_cs
      and "internal bool DealsContactDamage => _kind != MonsterField.ZiyuKind" in monster_skills_cs
      and "_player?.ApplyPoison(GameDefs.PoisonDuration)" in monster_all)
check("新怪·足訾号角增益友军 + 诸犍击退：号角遍历 EnemyGroup 给 buff，诸犍 ApplyKnockback",
      "ApplyHornBuff" in monster_skills_cs and "GameDefs.EnemyGroup" in monster_skills_cs
      and "HornSpeedMul" in monster_skills_cs and "SpeedMultiplier" in monster_all
      and "_player.ApplyKnockback(" in monster_skills_cs
      and "public void ApplyKnockback(Vector2 direction, float distance)" in master_cs)
check("新怪·毕方火区：场景 + 池 + 死亡点燃链路 + Master 灼烧口（绕过无敌帧）",
      "res://scripts/csharp/gameplay/FireZone.cs" in fire_zone_tscn
      and "CircleShape2D" in fire_zone_tscn
      and "FireZonePoolSize" in fire_field_cs and "IgniteAt(" in fire_field_cs
      and "monster.Kind == BifangKind" in mfield_cs and "FireZones?.IgniteAt(" in mfield_cs
      and "public void BurnTick(int damage)" in master_cs
      and "_playerInside.BurnTick(GameDefs.FireZoneDamage)" in fire_zone_cs)
check("新怪·池规范：火区与怪一致走预实例化池，ResetSkills 全量重置技能状态（无游玩中 Instantiate 怪/火区）",
      "zone = _scene.Instantiate<FireZone>()" in fire_field_cs
      and "ResetSkills()" in monster_all
      and "FireZones?.ClearAll()" in mfield_cs)
check("新怪·--new-monsters-smoke 专项冒烟：六机制逐项断言（狰/钦原/孟极/足訾/诸犍/毕方+灼烧）",
      'SmokeFlags.Has("--new-monsters-smoke")' in mfield_cs
      and all(x in mfield_cs for x in ("zheng_charge_then_dash", "qinyuan_poison",
                                       "mengji_lurk_then_pounce", "ziyu_horn_buff",
                                       "zhujian_knockback", "bifang_fire_zone", "fire_zone_burn"))
      and "NEWMON_SMOKE_JSON_BEGIN" in mfield_cs)

# ------------------------------------------------- 17. v0.0014+ 设置页 / 怪物图鉴
settings_cs = cs("core/SettingsService.cs")
setting_ui_cs = cs("ui/Setting.cs")
library_ui_cs = cs("ui/Library.cs")
codex_cs = cs("gameplay/MonsterCodex.cs")
setting_tscn = read(ROOT / "scenes" / "ui" / "Setting.tscn")
library_tscn = read(ROOT / "scenes" / "ui" / "Library.tscn")
start_cs = cs("ui/StartPage.cs")
pause_cs = cs("ui/PauseMenu.cs")
check("设置·ConfigFile 持久化：user:// 路径 + 音量/窗口/缩放/语言设置，不写 res://、不引入 autoload",
      'SettingsPath = "user://shanhai_settings.cfg"' in settings_cs
      and all(x in settings_cs for x in ("KeyMasterVolume", "KeyWindowMode", "KeyContentScale",
                                          "SetBusVolumeDb", "WindowSetMode", "ContentScaleFactor", "LinearToDb"))
      and "new ConfigFile()" in settings_cs
      and "class SettingsService" in settings_cs)
check("设置·UiSkin 动效默认开启",
      "OffsetTransformEnabled = true" in cs("ui/UiSkin.cs")
      and "public static bool ReducedMotion" not in cs("ui/UiSkin.cs"))
check("设置·场景与脚本齐备：Setting.tscn + Setting.cs，主音效音乐音量/窗口/分辨率/语言（无控制说明与关于）",
      'path="res://scripts/csharp/ui/Setting.cs"' in setting_tscn
      and all(x in setting_ui_cs for x in ("BuildVolume", "BuildEffectsVolume",
                                            "BuildMusicVolume", "BuildWindowMode", "BuildContentScale", "BuildLanguage"))
      and "BuildReducedMotion" not in setting_ui_cs
      and "BuildControlsHelp" not in setting_ui_cs and "BuildAbout" not in setting_ui_cs
      and "WindowModeLabels" in settings_cs and "ResolutionLabels" in settings_cs)
check("设置·overlay 模式：暂停菜单内嵌不切场景（保住当局进度），ProcessMode=Always + Closed 信号",
      "public bool OverlayMode" in setting_ui_cs
      and "ProcessMode = ProcessModeEnum.Always" in setting_ui_cs
      and "EmitSignal(SignalName.Closed)" in setting_ui_cs
      and "scene.Instantiate<Setting>()" in pause_cs
      and "_settingOverlay.Closed += OnSettingOverlayClosed" in pause_cs
      and "_settingOverlay.QueueFree()" in pause_cs)
check("设置·--settings-smoke 专项冒烟（默认值/落盘往返/UI 反映/焦点链/overlay/还原）",
      'SmokeFlags.Has("--settings-smoke")' in setting_ui_cs
      and "!OverlayMode && SmokeFlags.Has" in setting_ui_cs   # 防 overlay 副本递归触发冒烟
      and "SETTINGS_SMOKE_JSON_BEGIN" in setting_ui_cs
      and all(x in setting_ui_cs for x in ("config_round_trip", "ui_reflects_settings", "pause_overlay_mode",
                                            "smoke_restores_defaults")))
check("图鉴·数据表十条覆盖全部 kind：中文名/出处/机制/解锁波次，波次取 GameDefs 常量（不硬编码数值）",
      "public readonly record struct Entry" in codex_cs
      and codex_cs.count("new(MonsterField.") == 10
      and all(x in codex_cs for x in ("ShamblerKind", "ArmorKind", "RangedKind", "SlowKind", "ZhengKind",
                                       "QinyuanKind", "BifangKind", "MengjiKind", "ZiyuKind", "ZhujianKind"))
      and all(x in codex_cs for x in ("土蝼", "旋龟", "蠃鱼", "冰夷", "狰", "钦原", "毕方", "孟极", "足訾", "诸犍"))
      and "GameDefs.ZhengFirstWave" in codex_cs and "GameDefs.ZhujianFirstWave" in codex_cs)
check("图鉴·场景与脚本齐备：Library.tscn + Library.cs，左列表右详情、逐条选中更新、焦点链",
      'path="res://scripts/csharp/ui/Library.cs"' in library_tscn
      and all(x in library_ui_cs for x in ("BuildList", "Select(", "AddDetailLine", "FocusEntered += () => Select"))
      and "MonsterCodex.Count" in library_ui_cs)
check("图鉴·--library-smoke 专项冒烟（十条覆盖 kind/波次单调/列表/焦点/逐条详情/返回）",
      'SmokeFlags.Has("--library-smoke")' in library_ui_cs
      and "LIBRARY_SMOKE_JSON_BEGIN" in library_ui_cs
      and all(x in library_ui_cs for x in ("ten_entries_cover_all_kinds", "waves_ascending",
                                            "detail_updates_per_entry")))
check("UI 入口·开始页设置/图鉴按钮接线（不再打日志占位），设置场景路径存在",
      ("GetTree().ChangeSceneToFile(_settingScenePath)" in start_cs or "InkTransition.ChangeScene(this, _settingScenePath" in start_cs)
      and ("GetTree().ChangeSceneToFile(_libraryScenePath)" in start_cs or "InkTransition.ChangeScene(this, _libraryScenePath" in start_cs)
      and 'res://scenes/ui/Setting.tscn' in start_cs
      and 'res://scenes/ui/Library.tscn' in start_cs
      and "设置页尚未实装" not in start_cs and "图鉴页尚未实装" not in start_cs)

# ------------------------------------------------- 18. v0.0019 商人（SHOP-001）
merchant_cs = cs("gameplay/Merchant.cs")
merchant_stock_cs = cs("gameplay/MerchantStock.cs")
merchant_dialogue_cs = cs("ui/MerchantDialogue.cs")
merchant_tscn = read(ROOT / "scenes" / "gameplay" / "merchant.tscn")
merchant_dialogue_tscn = read(ROOT / "scenes" / "ui" / "MerchantDialogue.tscn")
check("商人·白天在场 / 天黑跑走 / 天亮回来 + 同款 E/A 提示 + 交互打开对话（Main 挂载）",
      'res://scenes/gameplay/merchant.tscn' in main_tscn and 'res://scenes/ui/MerchantDialogue.tscn' in main_tscn
      and "FleeAway" in merchant_cs and "ArriveHome" in merchant_cs and "PlayerInRange" in merchant_cs
      and "merchant_prompt" in merchant_cs and "InputDevice.InteractPrompt" in merchant_cs
      and "GetNode<Merchant>(\"Merchant\")" in root_cs and "GetNode<MerchantDialogue>(\"MerchantDialogue\")" in root_cs
      and "_merchant.FleeAway();" in root_cs)
check("商人·每日 4 件货（按日期固定种子、跨天轮换）+ 每件当日限购",
      "MerchantDailyStock = 4" in defs and "MerchantDailyStockPerItem = 1" in defs
      and "ForDate(string dateKey)" in merchant_stock_cs and "StableHash" in merchant_stock_cs
      and "IsSoldOut" in merchant_stock_cs and "EnsureToday" in merchant_stock_cs
      and "MerchantDailyState" in cs("gameplay/SaveData.cs"))
check("商人·对话界面 + 每日商城（魂魄购买 / 新手引导 / 本命只有一只不售卖）",
      'name="DialogueRoot"' in merchant_dialogue_tscn and "MERCHANT_SMOKE_JSON_BEGIN" in merchant_dialogue_cs
      and "merchant_dialogue_open" in merchant_cs and "merchant_buy_spends" in merchant_cs
      and "merchant_daily_four" in merchant_cs and "merchant_flees_at_night" in merchant_cs
      and "merchant_returns_at_dawn" in merchant_cs and "_merchantDialogue.Open(true)" in root_cs
      and "_merchantDialogue.Open(false)" in root_cs and "DialogueOpen" in root_cs
      and "OpenFateOffer" not in merchant_dialogue_cs)
check("商人·本命只有一个（开局选定、决定玩家升级方向）；商城只卖普通灵兽",
      "ChosenIdMeta" in cs("gameplay/SpiritCatalog.cs") and "OpenFateOffer" in root_cs
      and "merchant_fate_line" in cs("core/Localization.cs")
      and "本命灵兽只有一只" in cs("core/Localization.cs"))
check("HUD·右上角徽章由种子改为魂魄数量显示（随魂魄变化刷新）",
      "MakeSoulBadge" in cs("ui/UiSkin.cs") and "RefreshSoulBadge" in root_cs
      and "SoulText" in cs("ui/UiSkin.cs") and "UiSkin.MakeSeedBadge" not in root_cs
      and "UiSkin.SoulText(SaveGame.Data.Souls)" in root_cs)


# ------------------------------------------------- 20. v0.0021 本命系统 + 灵兽合成（FATE-001）
beast_cs = cs("gameplay/BeastCatalog.cs")
fate_tree_cs = cs("gameplay/FateTree.cs")
fate_root_cs = cs("core/GameRoot.Fate.cs")
fate_panel_cs = cs("ui/FateTreePanel.cs")
fate_tscn = read(ROOT / "scenes" / "ui" / "FateTree.tscn")
monster_ally_cs = cs("gameplay/Monster.Ally.cs")
loc_cs = cs("core/Localization.cs")
FATE_ASSERTS = ["points_follow_level", "tree_branches", "tree_ultimate_gate", "lifesteal_heals",
                "tree_modifiers", "invisible_blinds", "recruit_ally", "charm_flips_monster", "charm_expires",
                "mist_blinds", "devour_heals", "merge_to_ssr", "six_slots", "offer_guarantee",
                "fate_panel", "pets_sync_rarity", "input_actions"]


def _four(name):
    m = re.search(rf"{name} = \{{([^}}]*)\}}", defs)
    return [float(x.strip().rstrip("fF")) for x in m.group(1).split(",")] if m else []


check("FATE·灵兽特殊技能只有用户给出的三种（吞噬 / 迷雾 / 颠倒），分别属于饕餮 / 烛龙 / 穷奇",
      sorted(re.findall(r"^\s*(\w+) = \d+,?\s*$", beast_cs.split("public enum BeastSpecial")[1].split("}")[0], re.M))
      == ["Charm", "Devour", "Mist", "None"]
      and 'new("taotie", "饕餮", "Taotie", BeastSpecial.Devour)' in beast_cs
      and 'new("zhulong", "烛龙", "Zhulong", BeastSpecial.Mist)' in beast_cs
      and 'new("qiongqi", "穷奇", "Qiongqi", BeastSpecial.Charm)' in beast_cs
      and all(f'new("{c}", "灵兽' in beast_cs for c in "ABCDEF"))
check("FATE·稀有度 N→R→SR→SSR 四档，灵兽数值按档位单调变强（伤害↑ 间隔↓ 射程↑；特殊技能 R 起生效）",
      all(len(_four(n)) == 4 for n in ("BeastDamage", "BeastCooldown", "BeastRange", "DevourHeal", "MistCooldown",
                                       "MistDuration", "MistRadius", "CharmChance", "CharmDuration"))
      and _four("BeastDamage") == sorted(_four("BeastDamage")) and _four("BeastCooldown") == sorted(_four("BeastCooldown"), reverse=True)
      and _four("BeastRange") == sorted(_four("BeastRange")) and _four("CharmChance") == sorted(_four("CharmChance"))
      and _four("DevourHeal")[0] == 0 and _four("CharmChance")[0] == 0
      and "BeastSpecialMinRarity = 1" in defs and "BeastMaxSlots = 6" in defs
      and "SpiritAttackDamage = 2" in defs and _four("BeastDamage")[0] == 2)
check("FATE·近战按稀有度取数；颠倒先掷骰（中的那一下不造成伤害），吞噬在打死之后回血",
      "GameDefs.BeastDamage[r]" in attack_cs and "GameDefs.BeastCooldown[r]" in attack_cs and "GameDefs.BeastRange[r]" in attack_cs
      and "target.TakeDamage(_amount, this);" in attack_cs
      and attack_cs.index("_field?.Recruit(target, GameDefs.CharmDuration[r], GameDefs.CharmBonusHp)")
      < attack_cs.index("target.TakeDamage(_amount, this);")
      and "_player.Heal(GameDefs.DevourHeal[r]);" in attack_cs
      and "TakeDamage(int amount, Node? source = null)" in monster_cs)
check("FATE·迷雾在灵兽实体结算：周期展开雾圈，圈内敌怪丢失目标；雾圈 _Draw 不建节点",
      "BindField" in pet_cs and "_field.BlindAround(" in pet_cs and "public override void _Draw()" in pet_cs
      and "MistColor" in pet_cs and "SetProcess(Special == BeastSpecial.Mist" in pet_cs)
check("FATE·怪物的失明：迷雾 / 主角隐形期间不追、不放技能、不造成接触伤害；池激活 / 回收全量重置",
      "bool blind = IsBlindToPlayer(dt);" in monster_all
      and "if (_isAlly) { TickAlly(dt); return; }" in monster_all
      and "&& DealsContactDamage && !blind)" in monster_all
      and "if (blind) dir = Vector2.Zero;" in monster_all
      and "_player.Unseen" in monster_ally_cs and "public void MarkBlind(float seconds)" in monster_ally_cs
      and monster_all.count("ResetAllyAndBlind();") == 2 and "gameplay/Monster.Ally.cs" in MONSTER_PARTS)
check("FATE·倒戈（怪打怪）：吸收永久 / 颠倒限时，倒戈单位离开 Active 进 Allies，到期变回，阵亡走正常死亡链路",
      "public bool Recruit(Monster monster, float duration, int bonusHp)" in mfield_cs
      and "public void RevertAlly(Monster monster)" in mfield_cs and "public void BlindAround(" in mfield_cs
      and "private void DissolveAllies()" in mfield_cs and mfield_cs.count("_allies.Remove(monster);") == 2
      and "monster.Kind != ShamblerKind && float.IsInfinity(duration)" in mfield_cs
      and "private void TickAlly(float dt)" in monster_ally_cs and "field.RevertAlly(this);" in monster_ally_cs
      and "TintFor(_kind) * new Color(0.6f, 1.15f, 0.9f)" in monster_ally_cs)
check("FATE·主角隐形：Master.Unseen 置位期间半透明，恢复后颜色 / 移速还原",
      "public bool Unseen { get; set; }" in master_cs and "public float UnseenSpeedMul { get; set; } = 1f;" in master_cs
      and "Unseen ? GameDefs.UnseenAlpha" in master_cs and "* (Unseen ? UnseenSpeedMul : 1f)" in master_cs
      and "Player.Unseen = false;" in fate_root_cs and "Player.UnseenSpeedMul = 1f;" in fate_root_cs)
check("FATE·本命树 6 格从下往上：解锁(1) → 效果¹/冷却¹(各 2) → 效果²/冷却²(各 3) → 顶层合流(4，任一支线到顶)",
      "public const int NodeCount = 6;" in fate_tree_cs
      and all(x in fate_tree_cs for x in (
          "new(FateNodeId.Unlock, 1, null)", "new(FateNodeId.Power1, 2, FateNodeId.Unlock)",
          "new(FateNodeId.Haste1, 2, FateNodeId.Unlock)", "new(FateNodeId.Power2, 3, FateNodeId.Power1)",
          "new(FateNodeId.Haste2, 3, FateNodeId.Haste1)",
          "new(FateNodeId.Ultimate, 4, FateNodeId.Power2, FateNodeId.Haste2)"))
      and "public static bool PrereqMet(" in fate_tree_cs)
check("FATE·主角技能只有用户给出的三种（吸血 / 隐形 / 吸收），按本命灵兽对应，起点数值与用户给的一致",
      '"zhulong" => FatePower.Invisible' in fate_tree_cs and '"qiongqi" => FatePower.Recruit' in fate_tree_cs
      and all(x in defs for x in ("LifestealDuration = 5.0", "LifestealCooldown = 20.0", "LifestealHeal = 1",
                                  "InvisibleDuration = 4.0", "InvisibleCooldown = 25.0", "RecruitCooldown = 30.0"))
      and all(x in fate_root_cs for x in ("case FatePower.Invisible:", "case FatePower.Recruit:", "_lifestealTimer ="))
      and "MonsterField.ShamblerKind" in fate_root_cs)
check("FATE·技能点 = 局内主角等级（Lv1 一点，每升一级 +1），每局清零；不花魂魄、不读局外养成",
      "FateSkillPoints => Math.Max(0, _level.Level - FateSpent())" in fate_root_cs
      and "Array.Fill(_fateLearned, false);" in fate_root_cs and "private void ResetFateForNewRun()" in fate_root_cs
      and "ResetFateForNewRun();" in root_cs and "SetupFate(_chosenSpirit.Id);" in root_cs
      and not any(k in fate_root_cs for k in ("SaveGame", "AddSouls", "GrowthStat", "UpgradeCatalog", "SpendSouls")))
check("FATE·按键：Q / 手柄 X 放本命技能，Tab / 手柄 L1 开关本命树（Input Map 有两个 action）",
      '"physical_keycode":81' in _action_events("fate_skill") and '"button_index":2' in _action_events("fate_skill")
      and '"keycode":4194306' in _action_events("fate_tree") and '"button_index":9' in _action_events("fate_tree")
      and 'new("fate_skill")' in fate_root_cs and 'new("fate_tree")' in fate_root_cs
      and "CastFate();" in fate_root_cs and "ToggleFateTree();" in fate_root_cs)
check("FATE·本命树面板：独立场景（6 格 + 标题 / 点数 / 提示 / 底注）挂在 Main，开时暂停、关时恢复，手柄焦点链在场景里",
      (ROOT / "scenes" / "ui" / "FateTree.tscn").exists() and "res://scenes/ui/FateTree.tscn" in main_tscn
      and all(f'name="{n}" type="Button"' in fate_tscn for n in ("Unlock", "Power1", "Haste1", "Power2", "Haste2", "Ultimate"))
      and fate_tscn.count("focus_neighbor_top") == 6 and fate_tscn.count("focus_neighbor_bottom") == 6
      and "process_mode = 3" in fate_tscn
      and "GetTree().Paused = true;" in fate_panel_cs and "GetTree().Paused = false;" in fate_panel_cs
      and "root.TryLearnFate(id, out _)" in fate_panel_cs and "[Signal] public delegate void LearnedEventHandler();" in fate_panel_cs
      and "FateTreeIsOpen" in pause_cs and "FateTreeIsOpen" in root_cs)
check("FATE·HUD：等级条下方常驻本命技能状态与技能点提示（节点在 Hud.tscn），文本变化才重写",
      'name="FateLabel" type="Label" parent="Root/TopLeft/LevelPanel/LevelBox"' in game_hud_tscn
      and "Root/TopLeft/LevelPanel/LevelBox/FateLabel" in fate_root_cs and "BindFateHud(hud);" in root_cs
      and "private int _lastFateCd = -1;" in fate_root_cs)
check("FATE·中英双语：本命树 / 技能 / 卡片 / 队伍文案键齐全",
      all(k in loc_cs for k in ("fate_tree_title", "fate_tree_points", "fate_node_learned", "fate_node_locked",
                                "fate_power_lifesteal", "fate_power_invisible", "fate_power_recruit",
                                "fate_d_unlock_recruit", "fate_d_ult_lifesteal", "fate_d_power_allyhp",
                                "offer_owned", "offer_full", "roster_fate", "fate_hud", "fate_cooling")))
check("FATE·--fate-smoke 覆盖技能点 / 树 / 三技能 / 三特殊技能 / 合成 / 界面（17 条断言，断言只增不减）",
      "FATE_SMOKE_JSON_BEGIN" in fate_root_cs and '"--fate-smoke"' in root_cs
      and all(f'assertions["{k}"]' in fate_root_cs for k in FATE_ASSERTS)
      and "RunFateSmoke" in root_cs and "core/GameRoot.Fate.cs" in GAMEROOT_PARTS)


ok_all = all(c["ok"] for c in checks)
report = {"project": "山海幻灵", "version": VERSION, "result": "PASS" if ok_all else "FAIL",
          "checks": checks}
# 显式 newline="\n"：Windows 上 write_text/open 默认会把 \n 翻成 \r\n，
# 让本脚本自己产出的 docs/self-check.json 触发上面「无 CRLF 残留」检查（自检自伤）。
with (DOCS / "self-check.json").open("w", encoding="utf-8", newline="\n") as f:
    f.write(json.dumps(report, ensure_ascii=False, indent=2))
for c in checks:
    print(("PASS " if c["ok"] else "FAIL ") + c["name"] + ("  | " + c["detail"] if c["detail"] else ""))
print(f"\n{sum(c['ok'] for c in checks)}/{len(checks)} checks passed -> docs/self-check.json")
sys.exit(0 if ok_all else 1)
