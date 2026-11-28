using System;
using System.Collections.Generic;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using UnityEngine;

namespace VisibleHazards
{
    [BepInPlugin(PluginGuid, PluginName, PluginVersion)]
    public class Plugin : BaseUnityPlugin
    {
        public const string PluginGuid = "humanresistor.cu.visiblehazards";
        public const string PluginName = "Visible Hazards";
        public const string PluginVersion = "0.3.0";

        internal static ManualLogSource Log;

        internal static ConfigEntry<bool> CfgEnabled;
        internal static ConfigEntry<bool> CfgVerbose;
        internal static ConfigEntry<bool> CfgLogCameraInfo;
        internal static ConfigEntry<float> CfgInterval;
        internal static ConfigEntry<bool> CfgLiftTraps;
        internal static ConfigEntry<bool> CfgLiftEnemies;
        internal static ConfigEntry<bool> CfgLiftBloodSucker;
        internal static ConfigEntry<bool> CfgLiftTickNest;
        internal static ConfigEntry<int> CfgMaxLift;
        internal static ConfigEntry<float> CfgMargin;
        internal static ConfigEntry<int> CfgMaxCoverOrder;
        internal static ConfigEntry<float> CfgPrefetchMargin;
        internal static ConfigEntry<float> CfgPruneMargin;
        internal static ConfigEntry<bool> CfgFreezeWhileVisible;
        internal static ConfigEntry<float> CfgRefreshInterval;
        internal static ConfigEntry<bool> CfgAutoTest;

        private void Awake()
        {
            Log = Logger;

            CfgEnabled = Config.Bind("General", "Enabled", true, "总开关 / Master switch");
            CfgVerbose = Config.Bind("General", "VerboseLog", false, "被提升时打印（前 40 次），排查问题时再开 / Log lifts (first 40), for debugging");
            CfgLogCameraInfo = Config.Bind("General", "LogCameraInfo", false, "启动时打印一次相机视野尺寸（调参用，普通玩家不需要）/ Log camera view size once (for tuning)");
            CfgInterval = Config.Bind("General", "Interval", 0.25f, "层级更新间隔（秒）/ Update interval in seconds");
            CfgRefreshInterval = Config.Bind("General", "RefreshInterval", 1.5f, "对象清单与遮挡物网格的刷新间隔（秒）/ Cache refresh interval");
            CfgLiftTraps = Config.Bind("General", "LiftTraps", true, "提升陷阱 / Lift trap sprites");
            CfgLiftEnemies = Config.Bind("General", "LiftEnemies", true, "提升敌人 / Lift enemy sprites");
            CfgLiftTickNest = Config.Bind("General", "LiftTickNest", false, "蜱虫巢穴（踩上去才喷出蜱虫的触发体）默认不抬，抬起来等于剧透伏击 / Tick nests are ambush triggers, off by default");
            CfgLiftBloodSucker = Config.Bind("General", "LiftBloodSucker", false, "吸血虫属于背景层、不致命，默认不处理 / Blood suckers are background, off by default");
            CfgMaxLift = Config.Bind("General", "MaxLift", 2000, "层级上限 / Upper bound for sortingOrder");
            CfgMargin = Config.Bind("General", "Margin", 0.1f, "包围盒容差（格）/ Bounds tolerance");

            CfgPrefetchMargin = Config.Bind("AntiPop", "PrefetchMargin", 20f, "预取带宽度（格）/ Prefetch band in blocks");
            CfgPruneMargin = Config.Bind("AntiPop", "PruneMargin", 20f, "超出预取带多少格后把对象移出缓存（同时还原层级）/ Blocks beyond the prefetch band before eviction");
            CfgFreezeWhileVisible = Config.Bind("AntiPop", "FreezeWhileVisible", true, "屏幕内对象不改层级，避免跳变 / Do not change orders on screen");
            CfgMaxCoverOrder = Config.Bind("AntiPop", "MaxCoverOrder", 900, "层级高于它的 sprite 视为灯光/特效 / Sprites above this order are overlays");

            CfgAutoTest = Config.Bind("Testing", "AutoTest", false, "自动开局并连续过 9 层，输出全图统计后退出（测试用）/ Auto-run 9 layers and dump a report");

            var runner = gameObject.GetComponent<HazardRunner>();
            if (runner == null) runner = gameObject.AddComponent<HazardRunner>();
            runner.Init();

            Log.LogInfo($"Visible Hazards {PluginVersion} loaded");

            if (CfgAutoTest.Value)
            {
                Application.runInBackground = true;
                Log.LogWarning("AutoTest 已开启：自动开局 → 连续过层 → 写报告 → 退出");
                AutoTest.Start();
            }
        }
    }

    internal class HazardRunner : MonoBehaviour
    {
        private const int LogLimit = 40;
        private const float CellSize = 8f;

        private static readonly List<Type> TrapTypes = new List<Type>
        {
            typeof(BearTrap), typeof(SpikeStabberScript), typeof(FanTrap), typeof(MineScript),
            typeof(GunmineScript), typeof(TurretScript), typeof(CeilingTurret), typeof(SoundCannon),
            typeof(LaserDroneScript), typeof(SawbladeScript), typeof(GeyserScript),
        };

        private static readonly List<Type> EnemyTypes = new List<Type>
        {
            typeof(GuardScript), typeof(CrystalEnemy), typeof(ElderThornbackBehaviour),
            typeof(BloodSuckerScript), typeof(GrabberPlant),
            typeof(SpiderHandler), typeof(SpiderHandlerTBE),
        };

        // 有些敌人在预制体里没有我们能直接引用的组件，按对象名兜底识别
        internal static readonly string[] ExtraEnemyNamePrefixes =
        {
            // 生物（预制体名，实例一般是 name(Clone)）
            "shadecrawler", "cavetick", "bloodsucker", "spiderhandler", "thornback",
            "skullcrusher", "wallbiter", "snowstrider", "bouncecap",
            "overgrowntick", "grabbershroom", "grabberplant",
            // 会动的危险物
            "sidestabber",
        };

        private static readonly string[] EffectNames =
        {
            "light", "ligh", "bright", "flare", "glowfx", "square", "liquidfill", "pop",
            "gameobject", "particle", "spark", "beam", "halo", "shade", "dark", "darkness", "overlay",
        };

        private float _nextUpdate;
        private int _lastDepth = -999;
        private bool _wasGenerating;
        private bool _cacheDirty = true;
        private bool _loggedCamera;

        private readonly List<SpriteRenderer> _targets = new List<SpriteRenderer>();
        private readonly Dictionary<int, Component> _targetOwner = new Dictionary<int, Component>();
        private readonly Dictionary<long, List<SpriteRenderer>> _coverBuckets = new Dictionary<long, List<SpriteRenderer>>();
        private readonly Dictionary<int, int> _originalOrder = new Dictionary<int, int>();
        private readonly Dictionary<int, bool> _hazardCache = new Dictionary<int, bool>();
        private int _logged;

        internal static int StatScans;
        internal static int StatTargets;
        internal static int StatLifted;
        internal static int StatRestored;
        internal static readonly List<string> StatSamples = new List<string>();

        internal static void ResetStats()
        {
            StatScans = 0; StatTargets = 0; StatLifted = 0; StatRestored = 0; StatSamples.Clear();
        }

        internal void Init()
        {
            _nextUpdate = 0f;
            _cacheDirty = true;
        }

        private void Update()
        {
            try
            {
                AutoTest.Tick();
                if (!Plugin.CfgEnabled.Value) return;
                if (Time.time < _nextUpdate) return;

                _nextUpdate = Time.time + Mathf.Max(0.05f, Plugin.CfgInterval.Value);

                var cam = PlayerCamera.main;
                var world = WorldGeneration.world;
                if (cam == null || world == null) return;

                // 生成中：什么都不做，等生成结束的那一帧重建一次缓存
                if (world.generatingWorld)
                {
                    _wasGenerating = true;
                    return;
                }

                if (!_loggedCamera && Plugin.CfgLogCameraInfo.Value)
                {
                    var camComp = cam.GetComponent<Camera>();
                    if (camComp != null)
                    {
                        _loggedCamera = true;
                        float h = camComp.orthographicSize * 2f;
                        float w = h * camComp.aspect;
                        Plugin.Log.LogInfo($"相机视野: 高 {h:0.0} 格 × 宽 {w:0.0} 格（orthoSize={camComp.orthographicSize:0.0}, aspect={camComp.aspect:0.00}）");
                    }
                }

                int depth = (int)world.biomeDepth;
                if (_wasGenerating || _cacheDirty || depth != _lastDepth)
                {
                    _wasGenerating = false;
                    _cacheDirty = false;
                    _lastDepth = depth;
                    RebuildCachesAll();     // ← 全图扫描只在这里发生（每层一次）
                }

                Rect strict = ViewRect(cam, 0f);
                Rect prefetch = ViewRect(cam, Mathf.Max(0f, Plugin.CfgPrefetchMargin.Value));

                PickUpNewObjects(prefetch);   // 层内新生成的对象用物理盒查询补进来，不扫全图
                PruneFarObjects(prefetch);

                RunPass(strict);
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("Visible Hazards update: " + e.Message);
            }
        }

        /// <summary>换层时调用一次：全图扫描，建立本层的目标与遮挡物缓存。</summary>
        private void RebuildCachesAll()
        {
            _targets.Clear();
            _targetOwner.Clear();
            _hazardCache.Clear();

            var everything = new Rect(-100000f, -100000f, 200000f, 200000f);
            if (Plugin.CfgLiftTraps.Value) Collect(TrapTypes, everything);
            if (Plugin.CfgLiftEnemies.Value) Collect(EnemyTypes, everything);
            if (Plugin.CfgLiftEnemies.Value) CollectByName(everything);

            _coverBuckets.Clear();
            foreach (var sr in UnityEngine.Object.FindObjectsOfType<SpriteRenderer>())
            {
                if (sr == null || sr.sprite == null || !sr.enabled) continue;
                if (IsExcluded(sr.gameObject) || IsHazardObject(sr.gameObject) || IsLightOrEffect(sr)) continue;

                long key = CellKey(sr.transform.position);
                if (!_coverBuckets.TryGetValue(key, out var list)) _coverBuckets[key] = list = new List<SpriteRenderer>();
                list.Add(sr);
            }
        }

        /// <summary>层内用物理盒查询把新出现的对象补进缓存，不做全图扫描。</summary>
        private void PickUpNewObjects(Rect prefetch)
        {
            var cam = PlayerCamera.main;
            if (cam == null) return;

            var hits = Physics2D.OverlapBoxAll(prefetch.center, prefetch.size, 0f);
            foreach (var col in hits)
            {
                if (col == null) continue;
                var go = col.gameObject;

                // 目标：陷阱/敌人
                foreach (var t in TrapTypes)
                {
                    if (!Plugin.CfgLiftTraps.Value) break;
                    var c = go.GetComponent(t);
                    if (c != null) AddTarget(c);
                }
                foreach (var t in EnemyTypes)
                {
                    if (!Plugin.CfgLiftEnemies.Value) break;
                    if (t == typeof(BloodSuckerScript) && !Plugin.CfgLiftBloodSucker.Value) continue;
                    var c = go.GetComponent(t);
                    if (c != null) AddTarget(c);
                }

                // 按名字兜底的敌人
                string goName = go.transform.root.gameObject.name.ToLowerInvariant();
                foreach (var pre in ExtraEnemyNamePrefixes)
                {
                    if (!goName.StartsWith(pre)) continue;
                    if (pre == "bloodsucker" && !Plugin.CfgLiftBloodSucker.Value) break;
                    if (IsTickNest(go) && !Plugin.CfgLiftTickNest.Value) break;
                    var srn = go.GetComponent<SpriteRenderer>();
                    if (srn != null && srn.sprite != null && !_targets.Contains(srn))
                    {
                        _targets.Add(srn);
                        _targetOwner[srn.GetInstanceID()] = srn;
                    }
                    break;
                }

                // 遮挡物
                var sr = go.GetComponent<SpriteRenderer>();
                if (sr != null && sr.sprite != null && sr.enabled && !IsExcluded(go)
                    && !IsHazardObject(go) && !IsLightOrEffect(sr))
                    AddCover(sr);
            }
        }

        /// <summary>按名字兜底收集（暗影爬行者等预制体没有可直接引用的脚本类型）。</summary>
        private void CollectByName(Rect area)
        {
            foreach (var sr in UnityEngine.Object.FindObjectsOfType<SpriteRenderer>())
            {
                if (sr == null || sr.sprite == null || !sr.enabled) continue;
                if (!area.Contains(sr.transform.position)) continue;

                string n = sr.transform.root.gameObject.name.ToLowerInvariant();
                bool match = false;
                foreach (var pre in ExtraEnemyNamePrefixes)
                    if (n.StartsWith(pre)) { match = true; break; }
                if (!match) continue;

                if (n.StartsWith("bloodsucker") && !Plugin.CfgLiftBloodSucker.Value) continue;
                if (IsTickNest(sr.gameObject) && !Plugin.CfgLiftTickNest.Value) continue;
                if (_targets.Contains(sr)) continue;

                _targets.Add(sr);
                _targetOwner[sr.GetInstanceID()] = sr;
            }
        }

        private void AddTarget(Component comp)
        {
            // 防御：任何带 Body/Limb 的对象都是玩家或自身肢体，永远不当目标
            if (comp.GetComponentInParent<Body>() != null) return;
            if (comp.GetComponentInParent<Limb>() != null) return;

            var sprite = MainSprite(comp.gameObject);
            if (sprite == null) return;
            int id = sprite.GetInstanceID();
            if (_targetOwner.ContainsKey(id)) return;
            _targets.Add(sprite);
            _targetOwner[id] = comp;
        }

        private void AddCover(SpriteRenderer sr)
        {
            long key = CellKey(sr.transform.position);
            if (!_coverBuckets.TryGetValue(key, out var list)) _coverBuckets[key] = list = new List<SpriteRenderer>();
            if (!list.Contains(sr)) list.Add(sr);
        }

        /// <summary>把离开预取带很远的目标/遮挡物从缓存里剔掉，避免无限增长。</summary>
        private void PruneFarObjects(Rect prefetch)
        {
            float prune = Mathf.Max(4f, Plugin.CfgPruneMargin.Value);
            Rect wide = new Rect(prefetch.x - prune, prefetch.y - prune, prefetch.width + prune * 2f, prefetch.height + prune * 2f);

            for (int i = _targets.Count - 1; i >= 0; i--)
            {
                var t = _targets[i];
                if (t == null || !wide.Contains(t.transform.position))
                {
                    if (t != null)
                    {
                        int id = t.GetInstanceID();
                        // 淘汰前把层级还原，避免带着被抬过的值活到本层结束
                        if (_originalOrder.TryGetValue(id, out int orig))
                        {
                            t.sortingOrder = orig;
                            _originalOrder.Remove(id);
                            StatRestored++;
                        }
                        _targetOwner.Remove(id);
                    }
                    _targets.RemoveAt(i);
                }
            }

            var emptyKeys = new List<long>();
            foreach (var kv in _coverBuckets)
            {
                kv.Value.RemoveAll(sr => sr == null || !wide.Contains(sr.transform.position));
                if (kv.Value.Count == 0) emptyKeys.Add(kv.Key);
            }
            foreach (var k in emptyKeys) _coverBuckets.Remove(k);
        }

        private void Collect(List<Type> types, Rect prefetch)
        {
            foreach (var t in types)
            {
                if (t == typeof(BloodSuckerScript) && !Plugin.CfgLiftBloodSucker.Value) continue;

                var found = UnityEngine.Object.FindObjectsOfType(t);
                foreach (var obj in found)
                {
                    var comp = obj as Component;
                    if (comp == null) continue;
                    if (!prefetch.Contains(comp.transform.position)) continue;

                    if (comp.GetComponentInParent<Body>() != null) continue;
                    if (comp.GetComponentInParent<Limb>() != null) continue;

                    var sprite = MainSprite(comp.gameObject);
                    if (sprite == null) continue;

                    _targets.Add(sprite);
                    _targetOwner[sprite.GetInstanceID()] = comp;
                }
            }
        }

        private void RunPass(Rect strict)
        {
            StatScans++;
            foreach (var sprite in _targets)
            {
                if (sprite == null) continue;
                if (!_targetOwner.TryGetValue(sprite.GetInstanceID(), out var owner) || owner == null) continue;

                StatTargets++;
                Lift(sprite, owner, strict.Contains(sprite.transform.position));
            }
        }

        private void Lift(SpriteRenderer sprite, Component comp, bool onScreen)
        {
            Bounds target = sprite.bounds;
            float margin = Plugin.CfgMargin.Value;

            int maxCover = int.MinValue;
            string coverName = null;

            int cx = Mathf.FloorToInt(target.center.x / CellSize);
            int cy = Mathf.FloorToInt(target.center.y / CellSize);

            for (int dx = -1; dx <= 1; dx++)
            {
                for (int dy = -1; dy <= 1; dy++)
                {
                    long key = ((long)(cx + dx) << 32) ^ (uint)(cy + dy);
                    if (!_coverBuckets.TryGetValue(key, out var list)) continue;
                    foreach (var cover in list)
                    {
                        if (cover == null || cover == sprite) continue;
                        if (cover.sortingOrder <= sprite.sortingOrder) continue;

                        Bounds cb = cover.bounds;
                        if (cb.max.x + margin < target.min.x || cb.min.x - margin > target.max.x) continue;
                        if (cb.max.y + margin < target.min.y || cb.min.y - margin > target.max.y) continue;

                        if (cover.sortingOrder > maxCover)
                        {
                            maxCover = cover.sortingOrder;
                            coverName = cover.gameObject.name;
                        }
                    }
                }
            }

            int id = sprite.GetInstanceID();

            if (maxCover == int.MinValue)
            {
                if (onScreen && Plugin.CfgFreezeWhileVisible.Value) return;
                if (_originalOrder.TryGetValue(id, out int orig))
                {
                    sprite.sortingOrder = orig;
                    _originalOrder.Remove(id);
                    StatRestored++;
                }
                return;
            }

            int wanted = Mathf.Min(maxCover + 1, Plugin.CfgMaxLift.Value);
            if (wanted <= sprite.sortingOrder) return;
            if (onScreen && Plugin.CfgFreezeWhileVisible.Value && !_originalOrder.ContainsKey(id)) return;

            if (!_originalOrder.ContainsKey(id)) _originalOrder[id] = sprite.sortingOrder;
            sprite.sortingOrder = wanted;
            StatLifted++;

            string label = ownerLabel(comp);
            if (StatSamples.Count < 25)
                StatSamples.Add($"[{label}] {comp.GetType().Name} 被 {coverName} 遮住：{_originalOrder[id]} → {wanted}");

            if (Plugin.CfgVerbose.Value && _logged < LogLimit)
            {
                _logged++;
                Plugin.Log.LogInfo($"[{label}] {comp.GetType().Name} 被 {coverName} 遮住 → 层级 {wanted}（遮挡物 {maxCover}）");
            }
        }

        private static string ownerLabel(Component comp)
        {
            if (comp is BearTrap || comp is SpikeStabberScript || comp is FanTrap || comp is MineScript ||
                comp is GunmineScript || comp is TurretScript || comp is CeilingTurret || comp is SoundCannon ||
                comp is LaserDroneScript || comp is SawbladeScript || comp is GeyserScript) return "陷阱";
            return "敌人";
        }

        /// <summary>这个对象（或它的父级）是不是陷阱/敌人。是的话绝不能当遮挡物，否则会互相抬层级。</summary>
        private bool IsHazardObject(GameObject go)
        {
            if (go == null) return false;
            if (_hazardCache.TryGetValue(go.GetInstanceID(), out bool cached)) return cached;

            bool hazard = false;
            Transform t = go.transform;
            for (int depth = 0; depth < 3 && t != null && !hazard; depth++, t = t.parent)
            {
                var g = t.gameObject;
                foreach (var type in TrapTypes) if (g.GetComponent(type) != null) { hazard = true; break; }
                if (hazard) break;
                foreach (var type in EnemyTypes) if (g.GetComponent(type) != null) { hazard = true; break; }
                if (hazard) break;

                string n = g.name.ToLowerInvariant();
                foreach (var pre in ExtraEnemyNamePrefixes)
                    if (n.StartsWith(pre)) { hazard = true; break; }
            }

            _hazardCache[go.GetInstanceID()] = hazard;
            return hazard;
        }

        internal static SpriteRenderer MainSprite(GameObject go)
        {
            SpriteRenderer best = null;
            float bestArea = 0f;
            foreach (var sr in go.GetComponentsInChildren<SpriteRenderer>(true))
            {
                if (sr == null || sr.sprite == null) continue;
                float area = sr.sprite.bounds.size.x * sr.sprite.bounds.size.y;
                if (area > bestArea) { bestArea = area; best = sr; }
            }
            return best;
        }

        internal static bool IsLightOrEffect(SpriteRenderer sr)
        {
            if (sr.sortingOrder > Mathf.Max(100, Plugin.CfgMaxCoverOrder.Value)) return true;
            var go = sr.gameObject;
            foreach (var c in go.GetComponents<Component>())
                if (c != null && c.GetType().Name == "ParticleSystem") return true;
            foreach (var t in go.GetComponentsInParent<Component>(true))
                if (t != null && t.GetType().Name == "Light2D") return true;

            string n = go.name.ToLowerInvariant();
            foreach (var bad in EffectNames)
                if (n == bad || n.StartsWith(bad + " ") || n.StartsWith(bad + "(")) return true;
            return false;
        }

        internal static bool IsTickNest(GameObject go)
        {
            foreach (var c in go.GetComponentsInParent<Component>(true))
                if (c != null && c.GetType().Name == "CaveTickSpawner") return true;
            foreach (var c in go.GetComponentsInChildren<Component>(true))
                if (c != null && c.GetType().Name == "CaveTickSpawner") return true;
            return false;
        }

        private static bool IsExcluded(GameObject go)
        {
            if (go.GetComponent<Item>() != null) return true;
            if (go.GetComponent<Body>() != null) return true;
            if (go.GetComponent<Limb>() != null) return true;
            if (go.GetComponent<BearTrap>() != null || go.GetComponent<SpikeStabberScript>() != null) return true;
            if (go.GetComponent<TurretScript>() != null || go.GetComponent<SoundCannon>() != null) return true;
            if (go.GetComponent<LaserDroneScript>() != null || go.GetComponent<CeilingTurret>() != null) return true;
            if (go.GetComponent<GuardScript>() != null || go.GetComponent<CrystalEnemy>() != null) return true;
            return false;
        }

        private static long CellKey(Vector3 p) => ((long)Mathf.FloorToInt(p.x / CellSize) << 32) ^ (uint)Mathf.FloorToInt(p.y / CellSize);

        private static Rect ViewRect(PlayerCamera cam, float margin)
        {
            var c = cam.GetComponent<Camera>();
            if (c == null || !c.orthographic)
                return new Rect(cam.transform.position.x - 40f, cam.transform.position.y - 30f, 80f, 60f);

            float h = c.orthographicSize + margin;
            float w = c.orthographicSize * c.aspect + margin;
            Vector3 p = c.transform.position;
            return new Rect(p.x - w, p.y - h, w * 2f, h * 2f);
        }
    }
}
