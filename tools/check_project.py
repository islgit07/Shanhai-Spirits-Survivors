#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""山海幻灵 v0.0009 工程静态自检（离线，不启动 Godot）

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
VERSION = "0.0009"
# BlockField / GameRoot 已按职责拆成 partial 文件（P1 重构）。断言按「清单内全部文件拼接」检查，
# 且校验清单与磁盘一致——新增 partial 必须同步清单，否则自检直接红（防止拆分文件绕过回归网）。
EXPECTED_CS = 46
BLOCKFIELD_PARTS = ["gameplay/BlockField.cs", "gameplay/BlockField.Generation.cs",
                    "gameplay/BlockField.Query.cs", "gameplay/BlockField.Reachability.cs",
                    "gameplay/BlockField.Touch.cs"]
GAMEROOT_PARTS = ["core/GameRoot.cs", "core/GameRoot.Smoke.cs"]
SPIRITFOLLOW_PARTS = ["gameplay/SpiritFollow.cs",
                    "gameplay/SpiritFollow.Body.cs",
                    "gameplay/SpiritFollow.Seek.cs",
                    "gameplay/SpiritFollow.Yield.cs"]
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
check("BlockField partial 拆分清单与磁盘一致（新增 partial 必须同步本清单）",
      glob_names("gameplay", "BlockField*.cs") == sorted(p.split("/")[-1] for p in BLOCKFIELD_PARTS),
      ",".join(glob_names("gameplay", "BlockField*.cs")))
check("GameRoot partial 拆分清单与磁盘一致（冒烟在 GameRoot.Smoke.cs）",
      glob_names("core", "GameRoot*.cs") == sorted(p.split("/")[-1] for p in GAMEROOT_PARTS),
      ",".join(glob_names("core", "GameRoot*.cs")))
check("SpiritFollow partial 拆分清单与磁盘一致（让路/寻路/身体规则为独立 partial）",
      sorted(p.name for p in (ROOT / "scripts" / "csharp" / "gameplay").glob("SpiritFollow*.cs")
             if p.name != "SpiritFollowGroup.cs")
      == sorted(p.split("/")[-1] for p in SPIRITFOLLOW_PARTS),
      ",".join(sorted(p.split("/")[-1] for p in SPIRITFOLLOW_PARTS)))
check("冒烟注入与断言已抽到 GameRoot.Smoke.cs（GameRoot.cs 只留自举 + 相机 + 场景装配）",
      "SMOKE_JSON_BEGIN" in cs("core/GameRoot.Smoke.cs")
      and "SMOKE_JSON_BEGIN" not in cs("core/GameRoot.cs")
      and "public partial class GameRoot" in cs("core/GameRoot.Smoke.cs"))
check("BlockField 拆分后接口实现不丢（IStandableGrid / IBlockGeometry 在主文件）",
      "interface IStandableGrid" in cs("gameplay/BlockField.cs")
      and "public bool IsStandableCell" in cs("gameplay/BlockField.cs")
      and "public bool WorldToCell" in cs("gameplay/BlockField.cs"))
field = cs_parts(BLOCKFIELD_PARTS)
root_cs = cs_parts(GAMEROOT_PARTS)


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

# ---------------------------------------------------------------- 4. 保留项：移动手感
defs = cs("core/GameDefs.cs")
for key, label in [
    ("MasterMoveSpeed", "移动速度"),
    ("MasterJumpSpeed", "跳跃初速"),
    ("MasterJumpCutMul", "变高跳截断"),
    ("MasterFallGravityMul", "下落加重"),
    ("MasterApexGravityMul", "顶点滞空"),
    ("MasterMaxFallSpeed", "下落限速"),
    ("MasterCoyoteTime", "土狼时间"),
    ("MasterJumpBuffer", "跳跃缓冲"),
    ("MasterDropThroughTime", "下穿窗口"),
]:
    check(f"手感常量保留：{label}", re.search(rf"public const float {key} =", defs) is not None)
mover = cs("gameplay/PlatformMover.cs")
check("移动内核保留（PlatformMover + MoveAndSlide + 下穿）",
      "class PlatformMover" in mover and "MoveAndSlide" in mover and "DropThrough" in mover)
check("移动内核：上攀总开关走 MoveTuning（白箱可单独开）",
      "AutoClimbEnabled" in mover and "T.AutoClimbEnabled" in mover)
check("自动上攀：几何台沿探测（Ledge 结构 + ComputeClimb 纯几何方法）",
      "struct Ledge" in mover and "ComputeClimb" in mover)
check("自动上攀：翻越吸附写入移动内核（TryClimb + 移动后判定）",
      "TryClimb" in mover and "onFloorNow" in mover)
check("自动上攀：攀爬参数常量（ClimbReachUp / ClimbEdgeBand / ClimbStep）",
      "MasterClimbReachUp" in defs and "MasterClimbEdgeBand" in defs and "MasterClimbStep" in defs)
check("基础键鼠映射（5 action × 1 键，键盘保留；v0.0008 新增 interact=E）",
      all(a + "={" in pg for a in ("move_left", "move_right", "move_down", "jump", "interact"))
      and pg.count('"physical_keycode"') == 5)
# 手柄：键盘与手柄共用同一 action，游戏代码零改动（input-handling §5 推荐做法）。
# 校验具体枚举值与方向，避免只有字符串「InputEventJoypad」出现的假阳性。
def _action_events(action):
    start = pg.find(action + "={")
    end = pg.find("\n}\n", start)
    # Godot 4.8 保存时会把事件展开成多行（"button_index": 13 带空格），4.7 是单行紧凑写法；
    # 去掉冒号后的空白，两种序列化格式同一口径校验
    return pg[start:end].replace(": ", ":") if start >= 0 and end > start else ""

_left_ev = _action_events("move_left")
_right_ev = _action_events("move_right")
_down_ev = _action_events("move_down")
_jump_ev = _action_events("jump")
check("手柄映射：move_left = 十字键左(13) + 左摇杆左(axis0,-1)",
      '"button_index":13' in _left_ev and '"axis":0' in _left_ev and '"axis_value":-1.0' in _left_ev)
check("手柄映射：move_right = 十字键右(14) + 左摇杆右(axis0,+1)",
      '"button_index":14' in _right_ev and '"axis":0' in _right_ev and '"axis_value":1.0' in _right_ev)
check("手柄映射：move_down = 十字键下(12) + 左摇杆下(axis1,+1)",
      '"button_index":12' in _down_ev and '"axis":1' in _down_ev and '"axis_value":1.0' in _down_ev)
check("手柄映射：jump = A 键(0)",
      '"button_index":0' in _jump_ev)
check("手柄映射：每个 action 的事件数（左/右/下 3 个，跳跃 2 个）",
      _left_ev.count("Object(InputEvent") == 3
      and _right_ev.count("Object(InputEvent") == 3
      and _down_ev.count("Object(InputEvent") == 3
      and _jump_ev.count("Object(InputEvent") == 2)
check("手柄映射：事件类型为 Godot 4 joypad button / motion",
      pg.count("Object(InputEventJoypadButton") == 4
      and pg.count("Object(InputEventJoypadMotion") == 3)

# ---------------------------------------------------------------- 地形类型系统（MAP-TYPE）
cfg_cs = cs("gameplay/MapGenConfig.cs")
igen_cs = cs("gameplay/IMapGenerator.cs")
defgen_cs = cs("gameplay/DefaultMapGenerator.cs")
check("地形系统：配置卡片类 [GlobalClass] : Resource 且 28 个行为参数可编辑",
      "[GlobalClass]" in cfg_cs and "partial class MapGenConfig : Resource" in cfg_cs
      and cfg_cs.count("[Export] public") >= 28)
check("地形系统：策略接口 IMapGenerator 定义 Generate(field, seed, config)",
      "interface IMapGenerator" in igen_cs and "void Generate" in igen_cs)
check("地形系统：默认生成器实现接口并转交 Build(seed, config)",
      "class DefaultMapGenerator : IMapGenerator" in defgen_cs
      and "field.Build(seed, config)" in defgen_cs)
check("地形系统：默认配置卡片存在且被 Godot 挂上 MapGenConfig 脚本",
      (ROOT / "resources" / "maps" / "default.tres").exists()
      and 'script_class="MapGenConfig"' in read(ROOT / "resources" / "maps" / "default.tres")
      and "MapGenConfig.cs" in read(ROOT / "resources" / "maps" / "default.tres"))
# 卡片必须显式承载数值（不是 Godot 省略默认值的空壳），且关键项 == GameDefs 口径
_card = read(ROOT / "resources" / "maps" / "default.tres")
check("地形系统：配置卡片显式写入全部 28 个数值（所见即所得）",
      sum(1 for line in _card.splitlines() if "=" in line and not line.startswith("[") and "script" not in line) >= 28)
check("地形系统：卡片默认净空率 0.8 / 路径 2~3 / 粘液权重 0.01 与 GameDefs 一致",
      "BlockVerticalClearRatio = 0.8" in _card and "BackbonePathMin = 2" in _card
      and "BackbonePathMax = 3" in _card and "BlockWeightSlime = 0.01" in _card)
check("地形系统：BlockField 读 config 而非写死 GameDefs 行为参数",
      "MapGenConfig _cfg" in field and "Build(int seedValue, MapGenConfig config)" in field
      and field.count("_cfg.") >= 28)
check("地形系统：保留旧 Build(seed) 入口（探针/既有调用零改动）",
      "Build(int seedValue) => Build(seedValue" in field or "void Build(int seedValue)" in field)
check("地形系统：两个调用方走 IMapGenerator.Generate 且从卡片加载配置",
      "new DefaultMapGenerator()" in root_cs
      and "new DefaultMapGenerator()" in cs("tools/WhiteboxRoot.cs")
      and "GD.Load<MapGenConfig>(MapGenConfig.DefaultConfigPath)" in root_cs)
check("地形系统：网格维度/坐标基准不接 config（仍在字段初始化用 GameDefs）",
      "new BlockType[GameDefs.BlockRows, GameDefs.BlockCols]" in field
      and "-GameDefs.WorldHalfWidth" in field)
check("主角生命与接触伤害已接入（MONSTER-001：血量/无敌/死亡信号，旧「无 TakeDamage」约束随玩法解除）",
      "TakeDamage" in cs("gameplay/Master.cs")
      and "MasterMaxHp" in defs and "MasterInvulnTime" in defs)

# ---------------------------------------------------------------- 5. 保留项：地图生成
check("GND-001 地面层全覆盖硬约束", "BlockType.Normal, false" in field
      and "IsGroundContinuous" in field)
check("种子化地形（Rng.DeriveSeed64）", "DeriveSeed64" in field)
oneway_tscn = read(ROOT / "scenes" / "blocks" / "block_oneway.tscn")
check("单向平台独立碰撞层（DROP-001 下穿）",
      "collision_layer = 2" in oneway_tscn and "one_way_collision = true" in oneway_tscn)
check("方块随机分布（run 长度/空档/类型权重，MAP-003）",
      "BlockRunMax" in field and "BlockGapMax" in field and "PickType" in field)
check("自动上攀：地形导出可攀台沿（BlockField.GetLedges）", "GetLedges" in field)
check("自动上攀：主角接入台沿（Master.SetLedges）", "SetLedges" in cs("gameplay/Master.cs"))
check("MAP-005 上下净空常量（2 行 / 2 列 / 80% 达标 / 20% 破例）",
      all(k in defs for k in ("BlockVerticalClearRows", "BlockVerticalClearCols",
                              "BlockVerticalClearRatio", "BlockVerticalClearBreakChance"))
      and "BlockVerticalClearRatio = 0.80f" in defs)
check("MAP-005 生成期拒绝贴太近的装饰块（骨架豁免）",
      "HasNearVerticalNeighbor" in field
      and "BlockVerticalClearBreakChance" in field and "!purePlatform" in field)
check("MAP-005 末尾统计合规率 + 冒烟断言 >= 80%",
      "MeasureVerticalClearance" in field
      and "vertical_clear_80pct" in root_cs)
check("MAP-005 骨架层间距 3 行（中间空 2 格）", "LayerStepRows = 3" in defs)
check("MAP-005 不达标时修剪装饰块（骨架 / 地面受保护）",
      "EnforceVerticalClearance" in field and "_backboneCell" in field)
check("MAP-006 尽量少出现单个方块（BlockRunMin=2 + PruneIsolatedSingles + 断言）",
      "BlockRunMin = 2" in defs and "PruneIsolatedSingles" in field
      and "few_single_blocks" in root_cs)
check("MAP-007 地面到顶层完整路径验证与兜底（EnsureFullPathToTop + ComputeTrueReachability）",
      "EnsureFullPathToTop" in field and "ComputeTrueReachability" in field
      and "path_to_top_ok" in root_cs)
check("MAP-008 生成 2~3 条独立骨架路径（列带隔离 + 多路径断言）",
      "BackbonePathMin = 2" in defs and "BackbonePathMax = 3" in defs
      and "_paths" in field and "bandLeft" in field
      and "multi_path_ok" in root_cs)
check("开发用地图种子徽章（UiSkin + 游戏 / 白箱挂载 + 换种子刷新）",
      "MakeSeedBadge" in cs("ui/UiSkin.cs")
      and "MakeSeedBadge" in root_cs
      and "RefreshSeed" in cs("tools/WhiteboxRoot.cs")
      and "seed_ui_ok" in root_cs)
# ---------------------------------------------------------------- 5b. MAP-009 粘液块
probe_cs = read(ROOT / "tools" / "MapSeedProbe.cs")
slime_tscn = read(ROOT / "scenes" / "blocks" / "block_slime.tscn")
check("MAP-009 粘液块常量（1% / 组名 / 上限 3 / 减速 / 黏跳 / 黏回）",
      all(k in defs for k in ("BlockWeightSlime", "SlimeBlockGroup", "BlockSlimeMaxCount",
                              "SlimeSpeedMul", "SlimeAccelMul", "SlimeHopSpeed",
                              "SlimeHopGravity", "SlimeSnapGravity", "SlimeSnapTime",
                              "SlimeHopApexMax"))
      and "BlockWeightSlime = 0.01f" in defs
      and "BlockSlimeMaxCount = 3" in defs)
check("MAP-009 粘液块预制场景（零 PNG / 实体碰撞层 / 运行时纯色）",
      (ROOT / "scenes" / "blocks" / "block_slime.tscn").exists()
      and ".png" not in slime_tscn
      and "collision_layer = 1" in slime_tscn
      and "modulate = Color(0.36, 0.78, 0.42, 1)" in slime_tscn)
check("MAP-009 生成端：极低权重 + 硬上限 + 每图保底 1 块 + 最终统计",
      "BlockType.Slime" in field and "BlockWeightSlime" in field
      and "BlockSlimeMaxCount" in field and "EnsureSlimePresence" in field
      and "CountSlimeBlocks" in field)
check("MAP-009 实例化端：粘液碰撞体打组并计数（分组数 == 类型数）",
      "AddToGroup(SlimeGroup)" in field and "SlimeGroupedCount++" in field
      and "SlimeGroupedCount == field.SlimeCount" in probe_cs)
check("MAP-009 移动内核：脚下组识别 + 减速 + 极小起跳 + 黏回重力",
      "ComputeSlimeVertical" in mover and "ComputeSlimeTargetSpeed" in mover
      and "SlimeSnapGravity" in mover and "_slimeSnap" in mover
      and "IsInGroup(SlimeGroup)" in mover)
check("MAP-009 冒烟：粘液块传送 + 数量/减速/黏跳/黏回四条断言",
      "GetFirstSlime" in field and "SmokeTeleportToSlime" in root_cs
      and all(k in root_cs for k in ("slime_blocks_ok", "slime_slow_ok",
                                     "slime_no_jump_ok", "slime_snap_ok")))
check("MAP-009 黏跳模型单一来源（移动内核供冒烟 / 探针共用）",
      "SimulateSlimeHop" in mover and "SimulateSlimeHop" in root_cs
      and "SimulateSlimeHop" in probe_cs)
check("MAP-009 多种子探针校验粘液数量与分组 + 黏跳纯逻辑",
      "field.SlimeCount" in probe_cs and "field.SlimeGroupedCount" in probe_cs
      and "[SLIME_PROBE]" in probe_cs)
check("MAP-009 白箱图例列出粘液块与出现概率",
      "BlockField.Tint(BlockType.Slime)" in cs("tools/WhiteboxRoot.cs")
      and "粘液 1%" in cs("tools/WhiteboxRoot.cs"))
check("MAP-005 多种子探针存在", (ROOT / "tools" / "MapSeedProbe.cs").exists())

# ---------------------------------------------------------------- 5c. BUGFIX-FRAGILE 脆弱木板
fragile_tscn = read(ROOT / "scenes" / "blocks" / "block_fragile.tscn")

def fragile_touch_crosses_top(tscn):
    # 方块 1×1、中心 (0,0) → 顶面 y = -0.5。感应区必须「跨过」-0.5：
    # 完全埋在方块内部时，站在顶面的玩家碰撞体全在上方，BodyEntered 永不触发（踩不碎）。
    # 这里算几何而不是锁死具体数值，后续调整感应区尺寸只要仍跨顶面就保持 PASS。
    try:
        seg = tscn.split('id="touch_rect"')[1]
        sy = float(seg.split("size = Vector2(1, ")[1].split(")")[0])
        py = float(seg.split("position = Vector2(0, ")[1].split(")")[0])
    except (IndexError, ValueError):
        return False
    return (py - sy * 0.5) < -0.5 < (py + sy * 0.5)

check("BUGFIX-FRAGILE 感应区跨过方块顶面（几何行为断言，非锁死数值）",
      bool(fragile_tscn) and fragile_touch_crosses_top(fragile_tscn)
      and "[gd_scene load_steps=3 format=3" in fragile_tscn
      and ".png" not in fragile_tscn and "collision_mask = 1" in fragile_tscn)
check("BUGFIX-FRAGILE 生成 / 接线 / 碎块三项计数可观测",
      all(k in field for k in ("FragileCount", "FragileTouchWiredCount", "FragileBrokenCount"))
      and "FragileTouchWiredCount++" in field and "FragileBrokenCount++" in field)
def fragile_method_body(src, name, next_name):
    a = src.find(f"private void {name}")
    b = src.find(f"private void {next_name}", a)
    # 截掉后一个方法的 XML 注释，避免注释里的字样误判为方法体
    return src[a:b].split("/// <summary>")[0] if a >= 0 and b > a else ""


_start_body = fragile_method_body(field, "StartFragileBlink", "FinishFragileBreak")
_finish_body = fragile_method_body(field, "FinishFragileBreak", "BlinkThenFree")
check("BUGFIX-FRAGILE 物理回调内不做同步 RemoveChild（延迟释放统一收口）",
      bool(_start_body)
      and all(op not in _start_body for op in ("RemoveChild", "QueueFree", "DeferredRemove"))
      and "DeferredRemove(n)" in field and "DeferredRemove(body)" in field
      and "{ RemoveChild(n); n.QueueFree(); }" not in field)
check("BUGFIX-FRAGILE 冒烟用真实自由落下验证踩碎（传送 + 断言 + 报告字段）",
      "GetFirstFragile" in field and "SmokeTeleportToFragile" in root_cs
      and "fragile_break_ok" in root_cs and "fragile_broken" in root_cs
      and "_fragileBrokenBefore" in root_cs)
check("BUGFIX-FRAGILE 多种子探针校验感应区接线完整",
      "field.FragileTouchWiredCount == field.FragileCount" in probe_cs)
check("BUGFIX-FRAGILE 感应区只保留预制体单份实现（动态 AddTouchArea 死代码已删）",
      "AddTouchArea" not in field and 'GetNodeOrNull<Area2D>("Touch")' in field)

# ---------------------------------------------------------------- 5d. FRAGILE-BLINK 闪时可站 / 闪完才碎
_gamedefs = cs("core/GameDefs.cs")
_blink_body = field
_blink_root = root_cs
check("FRAGILE-BLINK 时长 1.5 秒 + 3 次白闪（GameDefs 常量）",
      "FragileBlinkDuration = 1.5f" in _gamedefs
      and "FragileBlinkCycles = 3" in _gamedefs)
check("FRAGILE-BLINK 视觉节点绑定 Sprite 的 Tween，闪烁结束回调才判碎",
      "BlinkThenFree(r, c, _nodes[r, c], _visuals[r, c])" in _start_body
      and "visual.CreateTween()" in _blink_body
      and "Colors.White" in _blink_body and "警示红" not in _blink_body
      and '"modulate", flashTint' in _blink_body
      and '"modulate", baseTint' in _blink_body
      and "FinishFragileBreak(r, c, body)" in _blink_body)
_blink_method = fragile_method_body(field, "BlinkThenFree", "Jelly")
check("FRAGILE-BLINK 只闪颜色、绝不缩放（无 scale / parallel 补间）",
      bool(_blink_method)
      and '"scale"' not in _blink_method
      and "Parallel" not in _blink_method
      and _blink_method.count('"modulate"') == 2)
check("FRAGILE-BLINK 闪烁期间方块仍是实体、可站立（不动碰撞 / 不计数 / 不摘 _alive）",
      bool(_start_body) and bool(_finish_body)
      and all(op not in _start_body for op in (
          "CollisionLayer", "CollisionMask", "Monitoring",
          "_alive[r, c] = false", "BlockCount--", "FragileBrokenCount++"))
      and "_blinking[r, c] = true" in _start_body
      and "if (!_alive[r, c] || _blinking[r, c]) return;" in _start_body
      and all(op in _finish_body for op in (
          "_alive[r, c] = false", "BlockCount--", "FragileBrokenCount++",
          "FragileBlinkFinishedCount++", "DeferredRemove(body)")))
check("FRAGILE-BLINK 起止计数可观测 + 冒烟验证闪时可站 / 闪完才碎",
      all(k in field for k in ("FragileBlinkStartedCount", "FragileBlinkFinishedCount"))
      and "FragileBlinkStartedCount++" in field and "FragileBlinkFinishedCount++" in field
      and "fragile_blink_ok" in _blink_root
      and "fragile_blink_finished_ok" in _blink_root
      and "fragile_standable_during_blink" in _blink_root
      and "_fragileStoodDuringBlink" in _blink_root
      and "_fragileBlocksBefore" in _blink_root
      and "fragile_blink_duration" in _blink_root)
check("FRAGILE-BLINK 白箱图例同步为闪时可站 / 1.5 秒后才碎",
      "白闪 3 次 / 1.5 秒后才碎（闪时可站立）" in cs("tools/WhiteboxRoot.cs"))

# ---------------------------------------------------------------- 5e. BOUNCE-JELLY 蹦蹦床动画
_jelly_body = fragile_method_body(field, "Jelly", "SpawnBounceRing")
_ring_body = fragile_method_body(field, "SpawnBounceRing", "OpenTreasure")
check("BOUNCE-JELLY 三段式参数集中在 GameDefs（压缩 / 回弹 / 余震 / 冲击环）",
      all(k in _gamedefs for k in (
          "BounceSquashTime", "BounceReleaseTime", "BounceSettleTime",
          "BounceSquashX", "BounceSquashY", "BounceStretchX", "BounceStretchY",
          "BounceDipY", "BounceLiftY", "BounceRingStart", "BounceRingEnd", "BounceRingTime")))
check("BOUNCE-JELLY 三段式：压扁 → 过冲回弹 → Elastic 余震 + 高亮回落",
      bool(_jelly_body)
      and all(k in _jelly_body for k in (
          "BounceSquashTime", "BounceReleaseTime", "BounceSettleTime",
          "Tween.TransitionType.Back", "Tween.TransitionType.Elastic",
          '"position:y"', '"modulate"', "flashTint", "SpawnBounceRing(r, c)", "BounceJellyStartedCount++"))
      and "if (visual == null || _jellyBusy[r, c]) return;" in _jelly_body)
check("BOUNCE-JELLY 只动 Visual 子节点，碰撞 / 弹射 / 地图几何零改动",
      bool(_jelly_body)
      and "visual.CreateTween()" in _jelly_body
      and all(op not in _jelly_body for op in (
          "CollisionLayer", "CollisionMask", "GlobalPosition", "Velocity", "RemoveChild", "QueueFree")))
check("BOUNCE-JELLY 冲击环是程序化 Line2D，零 PNG / 零新资源 / 播完自释放",
      bool(_ring_body)
      and "new Line2D" in _ring_body
      and "ring.Points = points" in _ring_body
      and '"modulate:a"' in _ring_body
      and "SetParallel(true)" in _ring_body
      and "Chain().TweenCallback" in _ring_body
      and "ring.QueueFree" in _ring_body
      and ".png" not in _ring_body)
check("BOUNCE-JELLY 冒烟：真实落下触发动画 + 玩家被弹起（含跳过兜底）",
      "GetFirstBounce" in field and "SmokeTeleportToBounce" in _blink_root
      and "bounce_jelly_ok" in _blink_root
      and "bounce_jelly_seen" in _blink_root
      and "bounce_launch_rise" in _blink_root)
check("BOUNCE-JELLY 白箱图例同步为蹦蹦床三段动画",
      "蹦蹦床压扁→回弹→余震 + 冲击环" in cs("tools/WhiteboxRoot.cs"))
_bounce_tscn = read(ROOT / "scenes" / "blocks" / "block_bounce.tscn")
check("BOUNCE-JELLY 感应区跨过方块顶面（否则站在顶面永远触发不了弹跳）",
      fragile_touch_crosses_top(_bounce_tscn)
      and "collision_mask = 1" in _bounce_tscn and ".png" not in _bounce_tscn)
_mover_cs = cs("gameplay/PlatformMover.cs")
check("BOUNCE-JELLY 弹射不再被贴地清零：内核一次性空中标记 + 两个玩家统一走内核",
      "ApplyExternalLaunch" in _mover_cs
      and "_externalLaunch" in _mover_cs
      and "Grounded = body.IsOnFloor() && !launched" in _mover_cs
      and all("MoverDriver.StepBody(this, _mover, delta, BounceRequested)" in p
              for p in (cs("gameplay/Master.cs"), cs("tools/WhiteboxPlayer.cs"))))

# ---------------------------------------------------------------- 10. MONSTER-001 怪物系统（v0.0007）
monster_cs = cs("gameplay/Monster.cs")
mfield_cs = cs("gameplay/MonsterField.cs")
monster_tscn = read(ROOT / "scenes" / "monsters" / "monster_shambler.tscn")
check("怪物系统：GameDefs 常量段齐全（血量/无敌/追速/跳速/接触伤害/池容量/上限/死亡定格）",
      all(k in defs for k in ("MasterMaxHp", "MasterInvulnTime", "MonsterContactDamage",
                              "MonsterMoveSpeed", "MonsterJumpSpeed", "MonsterStuckTime",
                              "MonsterStuckJumpCooldown", "MonsterChaseUpThreshold",
                              "MonsterSpawnMinDist", "MonsterSpawnMaxDist", "MonsterPoolSize",
                              "MonsterMaxActive", "MonsterSize", "DeathRestartDelay"))
      and "MasterMaxHp = 5" in defs and "MonsterPoolSize = 12" in defs)
check("怪物系统：地面追击怪场景（CharacterBody2D + 胶囊 + shambler 贴图 + Touch 感应区 mask=LayerActor）",
      (ROOT / "scenes" / "monsters" / "monster_shambler.tscn").exists()
      and "Monster.cs" in monster_tscn and "enemy_shambler.png" in monster_tscn
      and 'name="Touch" type="Area2D"' in monster_tscn and "collision_mask = 4" in monster_tscn
      and "CapsuleShape2D" in monster_tscn)
check("怪物系统：感应圈半径大于双方胶囊半径和（0.4+0.3=0.7，否则物理阻挡先于感应永不触发）",
      "radius = 0.8" in monster_tscn)
check("怪物系统：怪物实现 IBounceable + 加入 EnemyGroup + 复用移动内核（粘液/弹跳/转角自动生效）",
      "IBounceable" in monster_cs and "AddToGroup(GameDefs.EnemyGroup)" in monster_cs
      and "PlatformMover" in monster_cs and "ApplyExternalLaunch" in monster_cs)
check("怪物系统：接触伤害走 Area2D 信号维护布尔（逐帧零重叠查询）",
      "BodyEntered" in monster_cs and "BodyExited" in monster_cs
      and "_touchingPlayer" in monster_cs and "GetOverlappingBodies" not in monster_cs)
check("怪物系统：MonsterField 对象池（预实例化 + 上限拒绝 + 回收屏外 + 开局清空）",
      "MonsterPoolSize" in mfield_cs and "MonsterMaxActive" in mfield_cs
      and "-10000" in mfield_cs and "ReleaseAll" in mfield_cs and "PushWarning" in mfield_cs
      and "调试刷怪跳过" in mfield_cs)   # 调试刷怪上限一只（用户指定，不堆积）
check("怪物系统：Main.tscn 挂 MonsterField + HUD 调试刷怪按钮",
      "MonsterField.cs" in read(ROOT / "scenes" / "Main.tscn")
      and 'name="MonsterField"' in read(ROOT / "scenes" / "Main.tscn")
      and "调试：刷一只怪" in read(ROOT / "scenes" / "ui" / "CompanionHud.tscn")
      and "SpawnNearPlayer" in cs("ui/CompanionHud.cs"))
check("怪物系统：死亡回开始页（Died 信号 + 定格延迟 + 存活防护 + 冒烟锚点）",
      "Died" in root_cs and "PlayerDiedSeen" in root_cs
      and "StartPage.tscn" in root_cs and "DeathRestartDelay" in root_cs
      and "IsInstanceValid" in root_cs)
check("怪物系统：HP HUD（♥/♡ 文本 + HealthChanged 重绘）",
      "BuildHpHud" in root_cs and "HealthChanged" in root_cs and "生命" in root_cs)
check("怪物系统：--monster-smoke 独立冒烟（池/生成/落地/追踪/复用/接触/无敌/上限/回收/死亡/接口）",
      "MONSTER_SMOKE_JSON_BEGIN" in mfield_cs
      and all(k in mfield_cs for k in ("monster_pool_ok", "monster_spawn_ok", "monster_landed_ok",
                                       "monster_chase_ok", "monster_pool_reuse_ok",
                                       "monster_contact_damage_ok", "monster_invuln_ok",
                                       "monster_cap_ok", "monster_fall_recycle_ok",
                                       "monster_death_ok", "monster_bounce_capable_ok")))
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
      and "NightWaveTotal = 20" in defs and "WaveBreatherTime = 10.0" in defs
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
check("昼夜波次：篝火视觉程序化零 PNG（木堆 ArtBank 方块 + 火焰 CpuParticles2D 点燃才发射）",
      "ArtBank.MakeBox" in campfire_cs and "CpuParticles2D" in campfire_cs
      and "Emitting = lit" in campfire_cs and ".png" not in campfire_cs)
check("昼夜波次：天亮消散（DissolveAll 原地掉魂魄 + 淡出回池，不走击杀口径）",
      "DissolveAll" in mfield_cs and "天亮消散" in mfield_cs
      and "_souls?.SpawnAt" in mfield_cs)
check("昼夜波次：天亮升级 = 复用随从三选一弹窗（自动弹出，自带暂停）",
      "_companionOffer.Open()" in root_cs and "CompanionOfferNode" in root_cs
      and "night_offer_ok" in night_cs)
check("昼夜波次：背景昼夜切换（夜 = bg_eclipse + NightBackdropTint，昼 = bg_dusk）",
      "bg_eclipse" in root_cs and "NightBackdropTint" in root_cs and "SetBackdrop" in root_cs
      and "ApplyBackdropScale" in root_cs)
check("昼夜波次：HUD（顶部昼夜状态文本缓存去重 + 祈祷进度条）",
      "BuildNightHud" in root_cs and "UpdateNightHud" in root_cs
      and "_lastPhaseText" in root_cs and "_prayerBar" in root_cs)
check("昼夜波次：--night-smoke 十二条断言（白天起步/点燃/波1刷出/清场休整/波2推进/祈祷重置/天亮/消散/三选一/再点燃接第3波/20波胜利）",
      "NIGHT_SMOKE_JSON_BEGIN" in night_cs
      and all(k in night_cs for k in ("night_day_start", "night_ignite_ok", "night_wave1_spawn_ok",
                                      "night_wave1_clear_ok", "night_wave2_ok", "night_breather_ok",
                                      "night_prayer_reset_ok", "night_dawn_ok", "night_dawn_dissolve_ok",
                                      "night_offer_ok", "night_relight_ok", "night_victory_ok"))
      and "Wave == 3 && root.Campfire.Lit" in night_cs and "SetWaveForSmoke" in night_cs)
check("昼夜波次：主冒烟新增白天起步断言 + BeginRun 重置昼夜状态",
      "night_day_start" in root_cs and "ResetToDay" in root_cs and "SetBackdrop(false)" in root_cs)

check("Build 可重复调用时清空净空标记 _reserved", "Array.Clear(_reserved)" in field)
check("世界根保留相机跟随", "Lerp" in root_cs)
check("白箱保留（与游戏共用移动内核）",
      (ROOT / "scenes" / "Whitebox.tscn").exists()
      and "PlatformMover" in cs("tools/WhiteboxRoot.cs"))

# ---------------------------------------------------------------- 6. 零 PNG 白箱链路 / 开始页
whitebox = read(ROOT / "scenes" / "Whitebox.tscn")
block_scenes = "".join(read(p) for p in sorted((ROOT / "scenes" / "blocks").glob("*.tscn")))
loot_scene = read(ROOT / "scenes" / "fx" / "loot_drop.tscn")
check("白箱零 PNG：Whitebox.tscn 无贴图引用",
      ".png" not in whitebox and "Texture2D" not in whitebox)
check("白箱零 PNG：共用方块 / 掉落预制体无贴图引用",
      ".png" not in (block_scenes + loot_scene))
check("纯色纹理由 ArtBank 运行时生成（不依赖资源文件）",
      "PlainTexture" in cs("core/ArtBank.cs") and "PlainTexture" in field)
start = cs("ui/StartPage.cs")
start_tscn = read(ROOT / "scenes" / "StartPage.tscn")
check("开始页键盘导航（grab_focus + 上下焦点链）",
      "GrabFocus" in start and "FocusNeighbor" in start)
check("开始页 Help 节点保留（按键说明另处实现，不锁死文案）",
      'node name="Help" type="Label"' in start_tscn)
check("--smoke 从开始页自动进游戏（不挂死）",
      "IsSmokeRequested" in start and "ChangeSceneToFile" in start)

# ---------------------------------------------------------------- 7. 拆除确认
all_cs = "".join(read(p) for p in cs_files)
for gone in ["SpeciesDef", "OfferKind", "LegionUnit", "WildSpawner", "EssencePickup",
             "Projectile", "RunPhase", "SpiritTier", "class Hud", "class MainMenu",
             "static class Meta", "static class Run ", "class Signals"]:
    check(f"战斗/成长/UI 已拆除：{gone}", gone not in all_cs)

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
check("随从第2块：SpiritPet.Setup 套身份色 Tint 并按 pet.png 像素等比缩放（不拉伸）",
      "_sprite.Modulate = tint" in pet_cs and "def.Tint" in pet_cs
      and "uniform" in pet_cs and "_worldHeight" in pet_cs
      and "displayHeight" in pet_cs and "AppliedTint" in pet_cs
      and "TexturePath" in pet_cs)
check("随从第2块：SpiritSelect 从目录动态生成卡（加随从零代码）+ 写 SceneTree meta 选中",
      "SpiritCatalog.All" in select_cs and "petScene.Instantiate<SpiritPet>()" in select_cs
      and "SpiritCatalog.ChosenIdMeta" in select_cs and "SetMeta" in select_cs
      and "ChangeSceneToFile" in select_cs and "IsSmokeRequested" in select_cs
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

# ---------------------------------------------------------------- 7f. SPIRIT-FOLLOW 随从跟随（2026-11-16）
follow_cs = cs_parts(SPIRITFOLLOW_PARTS)
group_cs = cs("gameplay/SpiritFollowGroup.cs")
follow_defs = cs("core/GameDefs.cs")
follow_master = cs("gameplay/Master.cs")
follow_offer = cs("ui/CompanionOffer.cs")
follow_main = read(ROOT / "scenes" / "Main.tscn")
path_cs = cs("gameplay/SpiritPathfinder.cs")
block_cs = field

check("随从跟随：BFS 防卡死寻路（可站立网格 + 能力档案参数化，不写死跳跃跨度）",
      "class SpiritPathfinder" in path_cs and "FindPath" in path_cs
      and "struct SpiritNavProfile" in path_cs and "FromStats" in path_cs
      and "profile.MaxRise" in path_cs and "profile.MaxSpan" in path_cs
      and "profile.MaxDrop" in path_cs
      and "interface IStandableGrid" in block_cs and "IsStandableCell" in block_cs
      and "public bool IsStandableCell" in block_cs and "StandPoint" in block_cs
      and "SetNavProfile" in follow_cs and "SetMoveStats" in follow_cs
      and "SpiritNavProfile.FromStats" in follow_cs)
bounce_scene = read(ROOT / "scenes" / "blocks" / "block_bounce.tscn")
check("方块效果对所有角色生效：弹跳块识别玩家/随从/怪物组，随从实现 IBounceable",
      "collision_mask = 12" in bounce_scene
      and "GameDefs.MasterGroup" in block_cs and "GameDefs.SpiritGroup" in block_cs
      and "GameDefs.EnemyGroup" in block_cs
      and "IBounceable" in pet_cs and "ConsumeBounce" in pet_cs
      and "ConsumeBounce" in follow_cs and "BounceSpeed" in follow_cs
      and "_launchGrace" in follow_cs)
check("方块效果对所有角色生效：随从踩粘液同样减速且不能起跳",
      "SlimeSpeedMul" in follow_cs and "_onSlimeFloor" in follow_cs
      and "SampleFloorContact" in follow_cs and "IsOnSlime" in follow_cs)
check("随从跟随：卡死触发条件与兜底（远离 6 格持续 2.5s → BFS；5s 回不去 → 瞬移）",
      "SpiritFindPathDist" in follow_defs and "SpiritFindPathDelay" in follow_defs
      and "SpiritSeekTimeout" in follow_defs and "SpiritRepathInterval" in follow_defs
      and "_farTimer" in follow_cs and "_seekDuration" in follow_cs
      and "ForceSeekForSmoke" in follow_cs)

check("随从跟随：随从是 CharacterBody2D + CollisionShape2D（有真实碰撞体，非纯贴图）",
      'name="SpiritPet" type="CharacterBody2D"' in pet_scene
      and 'type="CollisionShape2D"' in pet_scene and "CapsuleShape2D" in pet_scene
      and "partial class SpiritPet : CharacterBody2D" in pet_cs
      and "CollisionLayer = GameDefs.LayerSpirit" in pet_cs
      and "GameDefs.LayerActor" in pet_cs)
check("随从跟随：角色碰撞分层（Actor / Spirit / SpiritTop），主角只对头顶平台产生踩踏碰撞",
      "public const uint LayerActor = 4u" in follow_defs
      and "public const uint LayerSpirit = 8u" in follow_defs
      and "public const uint LayerSpiritTop = 16u" in follow_defs
      and "CollisionLayer = GameDefs.LayerSolid | GameDefs.LayerActor" in follow_master
      and "GameDefs.LayerSpiritTop" in follow_master
      and "| GameDefs.LayerSpirit;" not in follow_master)
check("随从跟随：头顶踩踏平台是单向碰撞（上方可踩、侧面不挡），且够厚防高速穿过",
      'name="SpiritTop" type="StaticBody2D"' in pet_scene
      and "collision_layer = 16" in pet_scene
      and "RectangleShape2D" in pet_scene
      and "one_way_collision = true" in pet_scene)
check("随从跟随：随从之间也有碰撞体（mask 含 LayerSpirit）+ 固定五格落点间距 + 软分离",
      "collision_mask = 15" in pet_scene
      and "| GameDefs.LayerSpirit" in pet_cs
      and "FixedSlots" in follow_cs
      and "SeparateFromPets" in follow_cs)
check("随从跟随：静止不连跳（槽位纵向夹紧 + 跨层阈值 + 自救跳冷却 + 让路跳需主角在动）",
      "SpiritSlotLiftMax" in follow_defs and "SpiritJumpUpThreshold" in follow_defs
      and "SpiritStuckJumpCooldown" in follow_defs
      and "Mathf.Clamp(_slotOffset.Y" in follow_cs
      and "playerDy < -GameDefs.SpiritJumpUpThreshold" in follow_cs
      and "yielding && playerMoving" in follow_cs
      and "Mathf.Abs(dx) > 1.0f" in follow_cs
      and "JumpCount" in follow_cs)
check("随从跟随：参考 Boneraiser 的编队（黄金角个人落点 + 闲逛漂移 + 越远越快 + 死区停 + 呼吸）",
      "SlotOffset" in follow_cs and "2.39996f" in follow_cs
      and "SpiritFollowCatchUp" in follow_cs and "SpiritFollowStopRadius" in follow_cs
      and "_wander" in follow_cs and "SpiritBobHeight" in follow_cs
      and "ProcessPhysicsPriority" in follow_cs)
check("随从跟随：横板补充（跨层起跳 / 卡住自救 / 单向平台下穿 / 掉队瞬移）",
      all(k in follow_cs for k in ("SpiritFollowJumpSpeed", "SpiritFollowStuckTime",
                                   "SpiritFollowDropTime", "SpiritFollowTeleportDist")))
check("随从跟随：与主角让路 + AABB 硬分离（绝不叠在一起），被踩时停止移动",
      "SpiritAvoidRadius" in follow_cs and "SeparateFrom" in follow_cs
      and "ProbeStoodOn" in follow_cs and "IsStoodOn" in follow_cs
      and "LayerActor" in follow_cs and "SpiritBodyWidth" in follow_cs)
check("随从跟随：实体队伍 = 本命 + RunRoster 成员，Main 挂组、选卡后同步",
      'name="SpiritFollowGroup" type="Node2D"' in follow_main
      and "SpiritFollowGroup.cs" in follow_main
      and "RunRoster" in group_cs and "Primary" in group_cs and "Followers" in group_cs
      and "GetNode<SpiritFollowGroup>" in spirit_root
      and "RefreshCompanions" in spirit_root and "RefreshCompanions" in follow_offer)
check("随从跟随：让路 v2——前进方向通道让路 + 落点镜像身后 + 提前分离 + 让路跳",
      "SpiritYieldLaneLength" in follow_cs and "SpiritYieldLaneHalfHeight" in follow_cs
      and "_lastDirX" in follow_cs and "_facingX" in follow_cs
      and "SpiritFacingHoldTime" in follow_cs and "dynamicSlot" in follow_cs
      and "SpiritPushMargin" in follow_cs and "SpiritYieldJumpCooldown" in follow_cs
      and "d.Y > halfH * 0.55f" in follow_cs)
check("随从跟随：--follow-smoke 十三项断言（数量/收敛/不重叠/追赶/让路/踩头/静止不跳/随从互不重叠/BFS/卡死找回/召回/层/碰撞体）",
      "FOLLOW_SMOKE_JSON_BEGIN" in group_cs
      and all(k in group_cs for k in ("fate_plus_roster", "converge_near_player", "never_overlap",
                                      "catch_up_when_far", "yield_no_block", "ride_on_head",
                                      "idle_no_hopping", "spirit_no_overlap", "bfs_path_found",
                                      "stuck_recovery_by_bfs", "recall_when_lost",
                                      "bounce_affects_spirit", "slime_affects_spirit",
                                      "actor_layers", "has_collision_body")))
check("随从跟随：技能 / 数值 / 本命升级仍未实现（逐块推进，不越界）",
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
      and "-10000" in soulfield_cs and "PushWarning" in soulfield_cs)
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
      and "MonsterHp = 3" in defs and "SoulPickupPoolSize = 16" in defs)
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
check("暂停菜单：ESC 走 _UnhandledInput 原生按键，不改 Input Map / 不抢 UI 导航",
      "public override void _UnhandledInput" in pause_cs
      and "key.Keycode != Key.Escape" in pause_cs
      and "SetInputAsHandled" in pause_cs
      and "InputMap." not in pause_cs and '"_input"' not in pause_cs)
check("暂停菜单：继续=恢复 / 退出=回开始页（不关窗）/ 设置=占位页不越界",
      "GetTree().Paused = false" in pause_cs
      and 'StartScenePath = "res://scenes/StartPage.tscn"' in pause_cs
      and "ChangeSceneToFile(StartScenePath)" in pause_cs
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
check("局内随从：当局临时队伍，选新加入 / 同名合成资质+1，不写存档",
      "public const int MaxSlots = 4" in roster_cs
      and "public IReadOnlyList<RunCompanion> Members" in roster_cs
      and "existing.Quality++" in roster_cs
      and "_members.Add(new RunCompanion(id, NameOf(id)))" in roster_cs
      and "SaveGame" not in roster_cs and "user://" not in roster_cs)
check("局内随从：卡片纯占位（随从 A / 等级 1），零技能 / 零属性效果",
      "随从 {id}" in roster_cs and "等级 1" in offer_cs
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
      and "PlatformMover" in overview
      and "MAP-009" in overview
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

# ---------------------------------------------------------------- 输出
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
