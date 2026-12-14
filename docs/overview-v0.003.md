# 山海幻灵 · 项目现状全景（0.0003 回退后基线 · 现行 0.0020）

> 复核日期 2026-12-14（v0.0013 怪物扩展）。
> **文件名沿用历史命名 `overview-v0.003.md`，内容已按现行代码整体重写。**
> 旧 v0.003 战斗版只保留在 `docs/archive/v0.003/`；横板平台版（tag `v0.0009` 及之前）
> 只保留在 git 历史，**都不是现行代码**，不要照它们写新功能。

---

## 0. 一句话总览

**当前是一个「俯视平面 + 幸存者」骨架**（v0.001 大改，用户决定把横板平台跳跃换成吸血鬼幸存者式的平面）：
开始页 → 选本命 → 以篝火为原点的随机障碍地图 → 主角八方向自由移动（无重力、无跳跃）。
白天在篝火旁按 E 点燃黑夜，怪一波一波来袭，随从自动近战、怪死掉魂魄原地等玩家捡；
篝火旁长按 E 祈祷天亮并三选一升级；波次进度跨夜不清零，清完 20 波即胜利。
地图（v0.0011）按种子铺出石环 / 断墙 / 巨石阵 / 水塘、泥地 / 灵泉 / 荆棘 / 疾风带、宝箱和可撞碎的枯木。
v0.0012：怪出现前落点先闪红色预警叉；宝箱随机给魂魄或回血；篝火旁显示按键提示；支持手柄；
主角受击震屏红闪、怪物死亡炸粒子；没血后显示 YOU DIED，确认后回主页。

玩法口径（用户 2026-12-13 确认）：**俯视平面 / 随机散布障碍的开阔地 / 旧平台代码直接删 / 美术先用占位**。

## 1. 技术栈与版本

| 维度 | 现状 |
|---|---|
| 引擎 | Godot 4.8.0-stable_mono（Steam 版，`F:\SteamLibrary\steamapps\common\Godot Engine`），`gl_compatibility`，1280×720 / `canvas_items` / `expand` |
| 语言 | 全量 C#，`net10.0`，`Godot.NET.Sdk/4.8.0`，程序集与 namespace `ShanhaiSpiritsSurvivors` |
| 版本 | `0.0020`（2026-12-14，附注 tag `v0.0020`）修复商人巨大占位贴图 bug；二次元古风山海美术升级（商人立绘与对话面板/主角/幼灵兽/界面与古庭法阵） |
| 规模 | 44 个 `.cs`（`scripts/csharp/` 43 个 + `tools/` 1 个探针）约 7.3k 行；20 个 `.tscn`；零 GDScript、零 autoload、零第三方插件 |
| 主场景 | `res://scenes/StartPage.tscn`；游戏 `res://scenes/Main.tscn` |
| 架构 | **无静态状态类、无事件总线**：节点间靠 `+=` 信号与直接方法调用；对象池（怪物 / 魂魄 / 障碍）预实例化，游玩中零 Instantiate |
| 构建/导出 | 构建 `dotnet build ShanhaiSpiritsSurvivors.sln`；**导出必须有 `.sln`**，否则 C# 程序集不会被编译打包；预设 `export_presets.cfg` 已入库（Windows Desktop / `embed_pck` 单 exe / 只启 OpenGL3）；导出自包含，产物 `data_*/` 自带 .NET 运行时 |

## 2. 脚本清单与职责

| 文件 | 行数 | 职责 |
|---|---:|---|
| `core/GameDefs.cs` | 230 | 唯一数值表：平面世界、地图内容、局内等级、碰撞层、主角移动、随从跟随、怪物、昼夜波次、相机、局外成长 |
| `core/GameRoot.cs` | 327 | 主场景自举：节点装配、开局（铺地图 + 主角复位）、相机两轴跟随、生命 / 昼夜 HUD、死亡与胜利结算 |
| `core/GameRoot.Smoke.cs` | 269 | `--smoke` 冒烟注入与断言（GameRoot 的 partial，17 条断言） |
| `core/GameRoot.Level.cs` | 229 | **RUN-LEVEL 局内等级**：击杀 → 经验 → 升级弹三选一（连升排队）、血条下方等级 / 经验条 HUD、`--level-smoke` 十一条断言（partial） |
| `core/GameRoot.Feel.cs` | 341 | **FEEL-001 手感与反馈**：主角受击震屏红闪、YOU DIED 结算层、`--feel-smoke` 十四条断言（partial） |
| `core/SmokeFlags.cs` | 43 | 冒烟开关统一查询 + `--shot` 存图 + 共享 JSON 配置 + 等帧协程 |
| `core/InputDevice.cs` | 45 | **手柄 / 键鼠识别**：提示文字据此在 E / A 间切换（纯静态状态，无事件） |
| `core/ArtBank.cs` | 67 | PNG 缓存 + 运行时 2×2 纯白纹理（`PlainTexture` / `MakeBox`） |
| `core/Rng.cs` | 57 | `Stream(seed, domain)` 分域随机流；障碍地图走独立流，同种子必然同图 |
| `gameplay/PlaneField.cs` | 336 | **PLANE-001 平面世界 / PLANE-002 挡路物池**：有界正方形地面、程序化地面与格线、昼夜叠色、挡路物池（石头 / 水塘 / 枯木）、空位查询、枯木撞碎（另有 3 个 partial） |
| `gameplay/PlaneField.Formations.cs` | 151 | **形态生成**：石环 / 断墙 / 巨石阵 / 水塘各至少一个且顺序洗牌，再补散点与枯木（partial） |
| `gameplay/PlaneField.Zones.cs` | 215 | **效果区与宝箱摆放**：数量预算、不进净空圈、不压挡路物、彼此留间隔（partial） |
| `gameplay/PlaneField.Smoke.cs` | 287 | `--map-smoke` 地图内容冒烟，十条断言（partial） |
| `gameplay/MapZone.cs` | 213 | **效果区**：泥地 / 灵泉 / 荆棘 / 疾风带；经 `IZoneTarget` 向下通知，灵泉与荆棘只在有人时计时 |
| `gameplay/MapChest.cs` | 104 | **宝箱**：玩家走过去自动开启得魂魄（对象池） |
| `gameplay/Master.cs` | 148 | 主角：八方向移动（加减速 + 夹边界）、朝向翻转、**血量 / 接触伤害 / 回血 / 死亡信号**、地图效果区（泥地 / 疾风） |
| `gameplay/Monster.cs` | 222 | **平面追击怪**：二维直追、被障碍挡住沿切线绕行、接触伤害、受击闪烁、死亡淡出、死亡粒子、地图效果区（泥地 / 疾风）；由对象池管理 |
| `gameplay/MonsterField.cs` | 457 | **怪物对象池与刷怪口**：预实例化 128 只、上限拒绝、回收屏外、圆环刷怪落点、`--monster-smoke` 二十二条断言 |
| `gameplay/RunLevel.cs` | 48 | **RUN-LEVEL 局内等级**：纯数值（等级 / 经验 / 逐级结算 / 满级），不写存档 |
| `gameplay/SpawnMarker.cs` | 58 | **刷怪预警叉**：怪出现前在落点闪烁的红叉（对象池） |
| `gameplay/SoulField.cs` / `SoulPickup.cs` | 78 / 97 | 魂魄拾取物对象池（16 个）：怪死原地掉落，玩家走过去捡（Area2D 感应） |
| `gameplay/SpiritFollow.cs` | 214 | **随从跟随（平面版）**：环绕落点、闲逛、越远越快、二维让路、战斗位移叠加、圆分离、掉队召回 |
| `gameplay/SpiritFollowGroup.cs` | 290 | 随从实体队伍：生成 / 同步 / 槽位重排，`--follow-smoke` 十条断言 |
| `gameplay/SpiritPet.cs` | 106 | 随从实体：CharacterBody2D（mask = 0，不参与碰撞）+ 本命 / 队友外观 |
| `gameplay/SpiritMeleeAttack.cs` | 131 | 随从近战攻击组件：范围内自动出手、迎击位移愿望、命中反馈 |
| `gameplay/SpiritCatalog.cs` / `SpiritDef.cs` | 71 / 32 | 随从定义卡目录（扫 `res://resources/spirits/`）与身份数据卡 |
| `gameplay/RunRoster.cs` | 79 | 局内临时队伍：领取 / 合成资质，不写存档 |
| `gameplay/SaveGame.cs` / `SaveData.cs` | 193 / 97 | 单槽 JSON 存档（`user://`）+ 局外成长四项 |
| `gameplay/UpgradeCatalog.cs` / `UpgradeTreeDef.cs` | 63 / 116 | 升级树目录与定义卡 |
| `gameplay/NightDirector.cs` | 347 | **昼夜波次状态机**：20 波不断加怪、波间休整、天亮消散、跨夜不清零、20 波胜利；`--night-smoke` 十二条断言 |
| `gameplay/Campfire.cs` | 209 | **篝火**：E 键点燃 / 长按祈祷（不受伤约束）、程序化木堆与火焰（零 PNG） |
| `ui/StartPage.cs` | 92 | 开始页五按钮、焦点链、版本号、`--smoke` 延迟切场景 |
| `ui/UiSkin.cs` | 136 | 统一 UI 外观：StyleLabel / MakeLabel / MakeButton、语义色、种子徽章 |
| `ui/SpiritSelect.cs` | 156 | 本命选择页（动态生成卡片，写 SceneTree meta） |
| `ui/UpgradeScreen.cs` | 304 | 养成界面：主角树 + 局外成长 + `--smoke` 断言 |
| `ui/PauseMenu.cs` | 325 | ESC 双栏暂停菜单：继续 / 设置 / 退出 + 队伍列表 + `--pause-smoke` 十四条断言 |
| `ui/CompanionOffer.cs` | 198 | 三选一弹窗：领取 / 合成，`--offer-smoke` 六条断言 |
| `ui/CompanionHud.cs` | 35 | 调试 HUD：模拟升级按钮 + 刷一只怪按钮 |
| `tools/CSharpToolchainProbe.cs` | — | C# / Godot 运行时探针 `ok=1 engine=<引擎版本串>` |
| `tools/check_project.py` | — | 离线静态自检，输出 `docs/self-check.json`（226 条） |

## 3. 场景结构

- `StartPage.tscn`：Control + 5 Button + Help / 版本号 Label。**Help 文案是占位**，该文件由用户自行维护。
- `Main.tscn`：`WorldRoot`(GameRoot) → `Camera2D` / `PlaneField` / `Player` 实例 / `SpiritFollowGroup` / `MonsterField` / `SoulField` / `NightDirector` / `Campfire`（世界原点）/ `PauseMenu` / `CompanionHud` / `CompanionOffer`。
  世界根与各实体容器都开了 `y_sort_enabled`：**节点原点在脚底，谁在下面谁挡住上面的**。
- `Player.tscn`：`Node2D` → `CharacterBody2D`(Master.cs) + 脚底圆碰撞（半径 0.35）+ `Sprite2D`(player.png，原点挪到脚底)。
- `scenes/monsters/monster_shambler.tscn`：`CharacterBody2D`(Monster.cs, layer=4, mask=1) + 脚底圆碰撞（半径 0.3）+ Sprite2D(enemy_shambler.png) + `Touch` 感应区(Area2D mask=4, 半径 0.8)。
  感应圈必须大于双方脚底圆半径和 0.65，否则物理阻挡先于感应。
- `scenes/spirits/spirit_pet.tscn`：`CharacterBody2D`(SpiritPet.cs, layer=8, mask=0) + 碰撞形状（仅占位）+ `Sprite2D`(pet.png) + `Follow`(SpiritFollow) → `MeleeAttack`(SpiritMeleeAttack)。
- `scenes/fx/soul_pickup.tscn`：Area2D 拾取物（coin.png 归一化到 0.5×0.5）。
- `scenes/ui/*.tscn` 5 个：SpiritSelect / UpgradeScreen / PauseMenu / CompanionOffer / CompanionHud。

## 4. 输入与碰撞层（平面）

- **输入 5 个 action**：`move_left=A(65)` / `move_right=D(68)` / `move_down=S(83)` / `move_up=W(87)` / `interact=E(69)`。
  四向各带手柄十字键 + 左摇杆；**没有跳跃键**（v0.001 起 `jump` 换成 `move_up`）。
  主角用 `Input.GetVector` 读四向，斜走自动归一化（不会更快）。
- 开始页键盘导航走 Godot 内置 `ui_*` 焦点链，不新增 action。
- **碰撞层**：`1 = LayerSolid`（障碍）、`4 = LayerActor`（主角与怪）、`8 = LayerSpirit`（随从）。

| 物体 | layer | mask | 效果 |
|---|---|---|---|
| 主角 | 4 | 1 \| 4 | 被障碍和怪挡住 |
| 怪 | 4 | 1 | 只被障碍挡；怪与怪、怪与随从互不碰撞（为大量刷怪留余量） |
| 随从 | 8 | 0 | 幻灵不与任何东西碰撞，位置由 SpiritFollow 直接积分 |

- 怪物接触伤害走 `Touch` 感应区的 BodyEntered / BodyExited 信号维护布尔，逐帧零重叠查询。
- 世界边界不做碰撞体：三类移动体各自调 `GameDefs.ClampToWorld` 夹回 `[-28, +28]²`。

## 5. 平面世界（`PlaneField.cs`，PLANE-001）

- 以篝火为原点的有界正方形地面，`WorldHalfSize = 28`；主角出生在篝火正下方 1.5 格。
- **障碍地图按种子生成**：拒绝采样摆最多 60 个圆形障碍（半径 0.6~1.3），篝火周围 5 格净空圈内不放、
  障碍之间至少留 2 格空隙、离世界边至少 1.5 格。随机流走 `Rng.Stream(seed, "plane")`，同种子必然同图。
- 障碍是对象池：`_Ready` 一次建满 `StaticBody2D`，`Build(seed)` 只改位置 / 半径 / 显隐。
- 地面 / 格线 / 障碍全部程序化（纯色底 + `_Draw` 格线 + 正 20 边形），零 PNG；
  天黑时整个世界叠 `NightBackdropTint`，白天叠 `PlaneDayTint`。
- 对外接口：`Build(seed)`、`IsFree(pos, radius)`、`FindFreeSpot(center, minDist, radius, rng)`、
  `RingSpot`（在 MonsterField：玩家周围 4~8 格圆环上找一个不压障碍的落点）。
- 深度：Y 排序。角色贴图原点在脚底、碰撞圆也在脚底，所以站在障碍「后面」时会被障碍挡住。

### 5.1 地图随机内容（v0.0011，PLANE-002）

「预算 + 规则」保证多而不杂：每种内容有数量上下限；篝火净空圈内什么都不放；挡路物两两留空隙
（同一形态内 ≥1 格，其余 ≥2 格），人钻得过、不会被围死。全部对象池化，同一种子必然同图。

| 内容 | 数量 | 作用 | 平衡点 |
|---|---|---|---|
| 石环 | 每图 4~5 个形态里各至少 1 | 石头围一圈留 3 格开口 | 掩体圈，带怪绕圈 |
| 断墙 | 同上 | 一排 4~6 块石头，正中留缺口 | 分割战场 |
| 巨石阵 | 同上 | 3~4 块大石头一簇 | 大地标 |
| 水塘 | 同上 | 半径 2~3 的大圆，整块过不去 | 逼你绕路 |
| 枯木 | 6~10 根 | 挡路，但主角或怪撞上就碎 | 前期掩体，怪潮冲开后地图改变 |
| 泥地 | 3~5 片 | 移动 ×0.7 | 主角和怪一样慢 |
| 灵泉 | 2 个 | 每 3 秒回 1 血（只对主角） | 全图唯一回血点，容易被围 |
| 荆棘 | 3~5 片 | 进入即扣 1 血，之后每秒 1 血 | 可以引怪进去借地形杀怪 |
| 疾风带 | 1~2 条 | 顺风 +40%、逆风 −40% | 按自身速度算，站着不漂，怪逆风仍能挪进来 |
| 宝箱 | 2~3 个 | 走过去得 30 魂魄 | 奖励探索 |

效果区是不挡路的 `Area2D`，在 `BodyEntered / BodyExited` 时对进入者调 `IZoneTarget.ApplyZone`；
`Master` 与 `Monster` 只维护「在几片泥地里」和「风向」两个状态。数值全部在 `GameDefs` 的「地图内容」段。

### 5.2 局内等级（v0.0011 内，RUN-LEVEL，未升版）

经验和魂魄是两套：**经验是杀死怪就立刻到账**（被随从打死、被荆棘扎死都算；天亮消散不算），
**魂魄是怪死后掉在地上、走过去捡到才算你的**。两者互不影响。

| 项 | 值（`GameDefs` 的「局内等级」段） |
|---|---|
| 每杀一只 | 1 经验 |
| 升下一级要 | 5、8、11、14 …（5 + (等级−1) × 3） |
| 等级上限 | 30（20 波大约能升到 10 级出头） |
| 升级奖励 | 复用现成的随从三选一弹窗；连升几级就连弹几张 |
| 临时界面 | 血条下方一行「等级 N　经验 x/y」加一条蓝色经验条 |

每局从 1 级重新开始，不写存档。实现：`MonsterField` 只发 `MonsterKilled` 信号（信号向上），
`GameRoot.Level.cs` 记账、决定何时弹窗；`RunLevel` 是纯 C# 数值类。

### 5.3 手感与反馈（v0.0012，FEEL-001）

| 项 | 做法 | 数值（`GameDefs` 的「手感与反馈」段） |
|---|---|---|
| 刷怪预警 | `SpawnMarker` 在落点闪红叉，倒计时归零才生成怪；与怪池等量、对象池化 | 0.8 秒 |
| 怪变多 | 基础首波15；每波数量 = 12 + 3k + ⌊3k² / 4⌋；池 160、在场和预警合计最多 128、魂魄池 64 | 第 20 波 372 只，20 波合计 3015 只 |
| 宝箱 | 随机给魂魄或回血；满血时抽到回血改给魂魄 | 50% 回血、回 2 血 |
| 篝火提示 | 走进篝火旁头顶出现按键框 + 说明（点燃 / 长按祈祷），走远消失 | 键鼠 E、手柄 A |
| 手柄 | 移动 = 左摇杆 + 十字键；交互 = A；暂停 = Start；菜单导航 = 左摇杆 + 十字键；确认 = A / 回车 | — |
| 主角受击 | 掉血的同一帧：相机随机偏移并衰减、全屏红闪淡出、主角染红后半透明闪烁 | 震 0.25 秒、红闪 0.3 秒 |
| 怪物死亡 | 原地炸开一团粒子（每只怪自带一次性发射器，随池复用）+ 原有的缩小淡出 | 10 粒、0.35 秒 |
| YOU DIED | 压暗 + 标题淡入 + 暂停；1 秒后出现确认按钮并拿焦点，确认才回开始页 | — |

「最近用的是手柄还是键鼠」由 `InputDevice` 记录：`GameRoot._Input` 把原始输入交给它，没有事件、没有总线。

## 6. 平面移动与 AI

| 对象 | 做法 |
|---|---|
| 主角 | 朝输入方向加速（90）、松键刹车（110），顶速 8.0；`MotionMode.Floating`；`MoveAndSlide` 后夹回世界内 |
| 怪 | 朝玩家二维直追（顶速 2.2）；被障碍挡住靠滑行；想走走不动超过 0.3 秒 → 沿切线绕行 0.8 秒 |
| 随从 | 环绕落点（黄金角，半径 1.1 + 序号 × 0.22）；速度 = 6.4 + 距离 × 3.0（封顶 16）；主角前进通道内 → 让到侧后方；离主角超过 13 格直接回落点；与主角 / 同伴每帧圆分离 |

### 6.1 怪物变种（v0.0013）

`MonsterField.KindForWave` 按波次和出场序号混编，预警携带怪种，四种怪共享 24 个池位。
第 2 波起盔甲怪用两层护甲各抵挡一次命中。第 3 波起远程怪在 3 格内向固定红圈抛射，每 2.4 秒一次，0.9 秒后对半径 0.85 格内的玩家造成 1 点伤害。`MonsterShot.cs` 随怪物回收。
第 4 波起减速怪接触玩家时令移速降低 35%，持续 2 秒，触发间隔 4 秒。

## 7. 昼夜波次（`NightDirector.cs` + `Campfire.cs`，NIGHT-001）

- 阶段：`Day → (点燃) → Spawning → Clearing → Breather → … → RunWon`；天亮可在黑夜任意时刻发生。
- 第 1 波 15 只，每波数量按 `12 + 3k + ⌊3k² / 4⌋` 增长；每波按总量分时刷新，不是一次性全刷。第 1 波首批 1 只（后续波次首批约每 3 波 1 只、上限 4 只），首批后每批 `3 + ceil(k/2)` 只并先闪预警叉；间隔从 1.05 秒降至 0.55 秒，场上满员后等待空位继续补刷；只有本波名额用完且场上清空才进入清场阶段，波间休整 5 秒。
- 刷怪预警（v0.0012）：每只怪出现前 0.8 秒，落点上先闪一个红色叉；还在闪的预警算作「本波没刷完、场上没清空」。
- 玩家死亡（v0.0012）：压暗 + YOU DIED + 暂停，1 秒后出现「确认 · 返回主页」按钮，按了才回开始页。
- **波次进度跨夜不清零**（v0.0009）：天亮前当前波已清完 → 下一夜从下一波继续；没清完 → 重打这一波。
- 清完第 20 波 = 胜利：熄篝火、回白天、显示胜利文案，定格 3 秒回开始页。
- 篝火：白天按 E 点燃；黑夜长按 E 3 秒且期间不受伤 → 天亮（怪原地掉魂魄消散）+ 随从三选一弹窗。

## 8. 验证链（`docs/verification-2026-11-15.md`）

`dotnet build`（0 警告 0 错误）→ `tools/check_project.py`（**226/226 PASS**）→ 10 条无头冒烟：

| 冒烟 | 断言数 | 覆盖 |
|---|---:|---|
| `--smoke`（主） | 17 | 障碍地图、同种子一致、右移 / 上移 / 斜走、被障碍挡、世界边界、种子徽章、随从 / 存档通用项 |
| 整链 `--smoke` | — | 从开始页起跑，自动进游戏 |
| `--map-smoke` | 10 | 地图预算、通行性、同种子一致、泥地（主角与怪）、灵泉、荆棘、疾风带、宝箱、枯木 |
| `--monster-smoke` | 22 | 波次混编、破甲、落点躲避与命中、天亮取消抛射、减速与恢复、 池、生成、横竖双向追踪、复用、接触伤害、无敌帧、上限、死亡、魂魄掉落与拾取、近战、迎击 |
| `--follow-smoke` | 10 | 队伍数量、收敛、不重叠、追赶、让路、穿障碍、召回、碰撞层 |
| `--night-smoke` | 13 | 白天起步到点燃、波次推进、每波只数、祈祷重置、天亮、三选一、跨夜接第 3 波、20 波胜利 |
| `--pause-smoke` | 14 | 暂停菜单 |
| `--offer-smoke` | 6 | 三选一弹窗 |
| `--level-smoke` | 11 | 开局 1 级 0 经验、击杀加经验、经验与魂魄分离、升级即弹三选一并暂停、HUD 文字与经验条、关闭恢复、连升排队与接弹、天亮消散不给经验、经验曲线 |
| `--feel-smoke` | 17 | 刷怪预警（出叉 / 闪烁 / 到点生成 / 可取消）、宝箱（回血 / 满血改给魂魄）、天亮消散掉魂魄、地上魂魄满了不丢、篝火提示（E / A / 走远消失 / 祈祷文案）、受击特效（触发 / 衰减 / 回血不触发）、死亡粒子、YOU DIED（弹出 / 确认按钮 / 确认解除暂停） |

**引擎注意**：4.8 下无头启动编辑器（`--headless --editor`）对本工程必崩（引擎侧问题）；
需要让编辑器扫工程（如新增脚本生成 `.uid`）时用窗口方式 `--editor --quit`。

## 9. 刻意偏离（审查时不误判）

1. 数值硬编码在 `GameDefs`（而非 `ProjectSettings`）——数值唯一来源，用户指定。
2. 随从不参与物理碰撞（mask = 0）——幻灵穿墙穿怪，平面世界因此不需要寻路。
3. 怪与怪互不碰撞——为「以后大量刷怪」留的性能余量；代价是怪可以互相叠在一起，目前不做分离。
4. 角色 / 怪沿用侧视站立图「立着放」在俯视平面上——用户决定美术先用占位。
5. 开始页不放按键说明 —— 按用户规划另处实现。

## 10. 已知遗留（未处理，等待拍板）

- 美术全是占位：没有俯视地面贴图、没有行走动画、没有四方向贴图；`assets/art/` 的四张侧视背景图
  （`bg_dusk` / `bg_eclipse` / `bg_ash` / `bg_frost`）和平面版未用的敌人图在现行代码里零引用，只登记不删除。
- 地图内容全是程序化占位视觉（多边形色块）；没有贴图、没有昼夜以外的变化、效果区不消耗不刷新。
- 平衡数值（泥地 ×0.7、荆棘每秒 1 伤、疾风 ±40% 等）是未经真人试玩的起点，实测后调 `GameDefs`。
- 怪可能刷在效果区里（例如从荆棘里爬出来带着伤）；刷怪点目前不避开效果区。
- 怪共四种，`enemy_elite / runner / boss / turret` 贴图未用。
- 怪被障碍挡住时的绕行是「固定按玩家在哪一侧」的简单策略，复杂地形下可能绕远。
- 静态自检里存在「源码包含某字符串」型断言，验的是实现文本而非行为。
