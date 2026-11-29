# Visible Hazards — Casualties: Unknown

> 未知伤亡（Casualties: Unknown）的 BepInEx 5 插件：**被灌木、干草堆、尸体、石笋挡住时，陷阱和敌人的贴图会浮到遮挡物之上。**

- 中文 | [English](#english)
- 游戏版本：Casualties: Unknown **1.0.2**（正式版）
- 当前版本：**v0.3.0**

> ### ⚠️ AI 生成声明 / AI Disclosure
> **本项目的全部代码与文档由 AI（DeepSeek Harness 智能体）编写**，人类只提需求、做测试与验收。
>
> ### 📜 随便用 / Use it freely
> 采用 [MIT](LICENSE) 协议：**任何人都可以自由修改、再发布、商用、闭源二次分发**，只需保留版权与许可声明。
> **自制自用，如有雷同纯属巧合。**

---

## 简介

太太，你也不想灌木丛里藏地雷、尸体底下藏暗影爬行者吧。
这个 mod 把被挡住的陷阱和敌人的**显示层级抬到遮挡物之上**；而且抬层级只发生在屏幕外，不会出现东西从草后突然冒出来吸引你目光的情况。
做过性能优化，正常游玩不会很卡；当然你要是把陷阱倍率开到 3.0，那只能靠升级硬件了。

## 安装

1. 游戏根目录装 **BepInEx 5.4.23.5 x64**（装完能看到 `winhttp.dll` 和 `BepInEx` 文件夹）
2. 把 `VisibleHazards.dll` 放进 `BepInEx/plugins/`
3. 从 **Steam** 启动游戏

更新 DLL 前请先退出游戏，否则文件被占用会复制失败。

## 它解决什么问题

原版里陷阱和怪物的层级是预制体里烘焙好的，而灌木（`drybush`、`leadbush`、`mushroomrope`…）、
干草堆、尸体、石笋这类"大件装饰"的层级往往**比它们高**，于是会出现：

- 干草堆后面明明有只蜘蛛，你只看到一堆草
- 灌木后面埋着地雷，走过去才知道
- 暗影爬行者藏在尸体后面，完全看不见

**这不是设计上的伏击，是纯视觉遮挡**——你看不见它，它却照样打你。

本插件做的事只有一件：**当陷阱/敌人被别人挡住时，把它的 `sortingOrder` 抬到遮挡物之上。**

## 原理

原版自己就有类似写法，比如 `CorpseScript` 把尸体旁的掉落物设成 `尸体.order + 1`。
本插件把同样的"相对层级"思路做得更通用：

```
每 0.25 秒（可配置）对缓存里的陷阱/敌人做一次判定：
   在它周围（网格分桶，只查相邻 9 格）找所有
       - 画在它前面（order 更高）
       - 包围盒与它重叠
       - 不是灯光/粒子/特效
       - 不是掉落物/肢体/其它陷阱
   的 sprite → 取其中最高的 order，把陷阱/敌人的 order 抬到 +1
   （最多抬到 MaxLift，默认 2000）
没有任何东西挡它时：恢复原层级
```

### 防"突然闪现"

只"被挡住才抬"会带来一个副作用：玩家走近时能看见陷阱从草里"浮"出来。为此加了两层保护：

| 机制 | 作用 |
|---|---|
| **预取带**（默认 20 格） | 在你看清之前就把层级抬好，等你看到时已经是抬后的状态 |
| **可见区冻结** | 已经在画面上的对象，**不升也不降**，绝不跳变 |
| **远离恢复** | 离开预取带 `PruneMargin`（默认 20 格）以外、被移出缓存的那一刻恢复原层级（一次性操作，不增加持续开销） |

代价：一个被抬过的陷阱，就算它后来挪出了灌木范围，在你视野里仍保持高亮——这正是想要的效果。

### 参考：游戏视野实测

本机 1920×1080、aspect 1.78 下：`orthographicSize = 22.5`，即**屏幕高 45 格、宽 80 格**。
所以预取带 20 格 ≈ 屏幕外半圈四分之一屏高的缓冲，`PruneMargin` 20 格已经足够。

### 性能

| 时机 | 做什么 |
|---|---|
| 换层（世界生成完成那一帧） | 全图扫描一次，建立本层缓存（此时本来就在加载） |
| 层内每 0.25 秒 | 只遍历缓存 + 一次 `Physics2D.OverlapBoxAll(预取带)` 补新对象 + 网格桶查询 |
| 层内没有周期性全图扫描 | 是 |

## 配置

文件：`BepInEx/config/humanresistor.cu.visiblehazards.cfg`

| 键 | 默认 | 说明 |
|---|---|---|
| General / Enabled | true | 总开关 |
| General / VerboseLog | false | 被提升时打印（前 40 次），排查问题时再开 |
| General / LogCameraInfo | false | 启动时打印一次相机视野尺寸（调参用） |
| General / Interval | 0.25 | 层级更新间隔（秒） |
| General / RefreshInterval | 1.5 | 保留项（现在换层才重建缓存） |
| General / LiftTraps | true | 提升陷阱 |
| General / LiftEnemies | true | 提升敌人 |
| General / LiftBloodSucker | false | 吸血虫属于背景层、不致命，默认不处理 |
| General / MaxLift | 2000 | 层级上限 |
| General / Margin | 0.1 | 包围盒判定容差（格） |
| AntiPop / PrefetchMargin | 20 | 预取带宽度（格） |
| AntiPop / PruneMargin | 20 | 超出预取带多少格后移出缓存（并还原层级） |
| AntiPop / FreezeWhileVisible | true | 屏幕内对象不改层级 |
| AntiPop / MaxCoverOrder | 900 | 层级高于它的 sprite 视为灯光/特效，不当遮挡物 |
| Testing / AutoTest | false | 自动跑 9 层并输出全图统计（会禁用成就） |

> **升级提示 / After upgrading**：BepInEx **不会覆盖已存在的配置值**（BepInEx does not overwrite existing config values）。
> 旧 `cfg` 里保留的是你原来的设置；新版本若改了某些默认值（例如把日志默认关掉），
> 需要手动改，或直接删掉 `cfg` 让插件按新默认值重新生成。
> The old cfg keeps your previous values; if a new version changes a default (e.g. logging now off),
> edit the cfg manually or delete it so the plugin regenerates it.

## 覆盖的对象（含官方中文名）

### 陷阱 / 机关

| 脚本 / 预制体 | 官中名称 |
|---|---|
| `BearTrap` | 老旧机械（捕兽夹） |
| `SpikeStabberScript` | 老旧机械（尖刺刺击器） |
| `FanTrap` | 老旧机械（风扇） |
| `MineScript` / `GunmineScript` | 地雷 / 枪地雷 |
| `TurretScript` / `CeilingTurret` | 炮塔 / 顶置炮塔 |
| `SoundCannon` | 音波炮 |
| `LaserDroneScript` | 冷冻无人机 |
| `SawbladeScript` | 圆锯片 |
| `GeyserScript` | 间歇泉 |
| `bouncecap` | 弹力菇 |
| `sidestabber` | 穿刺菇 |
| `grabberplant` / `grabbershroom` | 抓缠草 / 抓缠菇 |

### 生物

| 预制体 / 脚本 | 官中名称 | 说明 |
|---|---|---|
| `spiderhandler` / `SpiderHandler` / `SpiderHandlerTBE` | 蜘蛛 | 两套控制器 |
| `shadecrawler` | 暗影爬行者 | 名字识别 |
| `cavetick` | 洞穴蜱虫 | 单只生物 |
| `overgrowntick` | 巨型蜱虫 | 名字识别 |
| `wallbiter` | 沙行兽 | 名字识别（英文 Sand stalker） |
| `skullcrusher` | 碎颅者 | 名字识别 |
| `thornbackyoung` / `thornbackelder` | 棘背兽 / 棘背兽长老 | 名字识别 |
| `snowstrider` | 雪行者 | 名字识别 |
| `guard` | 员工 | `GuardScript` |
| `crystalenemy` | 显现体 | `CrystalEnemy` |

### 明确不处理

| 对象 | 官方名称 | 原因 |
|---|---|---|
| `caveticks`（挂 `CaveTickSpawner`） | 蜱虫巢穴 | 踩上去才喷出 16 只蜱虫，抬层级等于剧透伏击；`LiftTickNest` 可开 |
| `bloodsucker` | 吸血虫 | 属背景层、不致命；`LiftBloodSucker` 可开 |
| `mindwipe` | 精神抹除剂 | 是药瓶；`MindwipeScript` 是喝下后挂在**玩家自己身上**的状态脚本，不是生物 |
| `pussack` | 脓血袋 | 静止的脓包建筑，破裂只会喷血/弹飞，不需要提前看见 |
| `frigiant` | **寒霜草** | 是植物，不是生物 |
| `wallflower` | — | 纯装饰（一层上千个），不做处理 |
| 掉落物 / 肢体 / 灯光 / 粒子 | — | 作为遮挡物时排除，本身也不抬 |

## 联机

**天然兼容，不需要任何适配。**

- 只改本机的 `SpriteRenderer.sortingOrder`，不碰游戏状态、不发包
- Together 的同步表里没有 sortingOrder（它只在背包槽、举座、特效等少数地方自己改）
- 服务端不需要安装；装了的客户端各自看到效果，没装的照旧

## 构建（改代码才需要）

普通用户不用编译，直接下载 Release 里的 DLL 即可。需要 .NET SDK（本机 8.0.400 验证）：

```
dotnet build VisibleHazards.csproj -c Release
# 产物 bin/Release/netstandard2.1/VisibleHazards.dll
```

目标框架必须 **netstandard2.1**，引用游戏 `Managed` 下的 `Assembly-CSharp.dll`、`UnityEngine.dll`、
`UnityEngine.CoreModule.dll`、`UnityEngine.Physics2DModule.dll`，以及 `BepInEx/core` 的
`BepInEx.dll`、`0Harmony.dll`。

## 开发者问题参考（Dev notes）

### 1. 灯光层会被误判成遮挡物

第一版用"包围盒重叠 + order 更高"判定遮挡，结果 60% 的"遮挡"其实是灯光：
`light` / `Light` / `bright` / `Square` / `LiquidFill` 这些 sprite 层级在 1500 左右、包围盒巨大，
把陷阱一路抬到 2000。修法：按名字、粒子组件、`Light2D` 组件过滤，并加 `MaxCoverOrder` 上限。

### 2. `FindObjectsOfType` 是全局扫描，不能周期性调用

第一版每 1.5 秒扫一次全图 sprite、每 0.15 秒扫 19 种类型，正常游戏就卡。
正确做法：**全图扫描只在换层时做一次**，层内用 `Physics2D.OverlapBoxAll(预取带)` 补新对象。

### 3. 屏幕内改层级会闪

不加保护时，玩家走近会看到"陷阱从草里浮出来"。用预取带 + 可见区冻结解决。

### 4. 用 `FindObjectsOfType` 扫全图统计时要注意口径

自动测试里统计"被遮挡数"必须用全图口径，否则玩家站着不动时样本几乎为 0，结论不可信。

## English

> Casualties: Unknown BepInEx 5 plugin: **traps and enemies are lifted above whatever prop covers them**, without popping in on screen.

### Overview

You would rather not have a mine under that bush, or a shade crawler behind that corpse, right?
Traps and enemies are raised above whatever prop covers them - and the lift only happens while they are **off screen**, so nothing pops out in front of you and steals your attention.
Performance was taken into account, so a normal run stays smooth. Of course, if you push the trap multiplier to 3.0, only better hardware is going to save you.

A BepInEx 5 plugin for **Casualties: Unknown 1.0.2** that lifts trap and enemy sprites above whatever
world prop (bush, hay pile, corpse, stalagmite…) is currently drawn in front of them.

### How it works

Every 0.25 s the plugin checks each known trap/enemy: it looks for sprites that are drawn in front of it
(higher `sortingOrder`), overlap its bounds, are not lights/particles/effects, and are not items or limbs.
If found, the trap/enemy `sortingOrder` is raised to `cover + 1` (capped by `MaxLift`). When nothing covers
it any more, the original order is restored — the same relative-order trick the game itself uses in
`CorpseScript`.

### No popping

- **Prefetch band** (20 blocks): orders are raised before the object is on screen.
- **Freeze on screen**: objects already visible are never changed, so nothing visibly jumps.
- **Restore far away**: original order comes back only when far outside the prefetch band.

### Performance

A full scene scan happens **once per layer** (right after world generation). During gameplay only the cached
list plus one `Physics2D.OverlapBoxAll` over the prefetch band is processed — no periodic global scans.

### Multiplayer

Fully compatible, no adaptation needed: the plugin only changes local `SpriteRenderer.sortingOrder`, sends no
network traffic, and Together does not synchronise sorting orders. Clients that install it see the effect;
clients that do not keep the vanilla look.

### Configuration / Install / Build

See the Chinese sections above. Drop `VisibleHazards.dll` into `BepInEx/plugins/`; build with
`dotnet build VisibleHazards.csproj -c Release` (target **netstandard2.1**).

## License

[MIT](LICENSE) © 2026 humanresistor — free to modify and redistribute, including closed-source.
