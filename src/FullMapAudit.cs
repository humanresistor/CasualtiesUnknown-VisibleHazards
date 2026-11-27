using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace VisibleHazards
{
    /// <summary>
    /// 全图统计（只在测试模式调用）：遍历整张图的陷阱/敌人，判断有多少被世界物件遮挡、
    /// 遮挡物都是什么、需要提升多少层级。不做任何修改。
    /// </summary>
    internal static class FullMapAudit
    {
        private const float CellSize = 8f;

        private static readonly List<Type> AllTypes = new List<Type>
        {
            typeof(BearTrap), typeof(SpikeStabberScript), typeof(FanTrap), typeof(MineScript),
            typeof(GunmineScript), typeof(TurretScript), typeof(CeilingTurret), typeof(SoundCannon),
            typeof(LaserDroneScript), typeof(SawbladeScript), typeof(GeyserScript),
            typeof(GuardScript), typeof(CrystalEnemy), typeof(ElderThornbackBehaviour),
            typeof(BloodSuckerScript), typeof(GrabberPlant),
            typeof(SpiderHandler), typeof(SpiderHandlerTBE),
        };

        internal static List<string> Run()
        {
            var lines = new List<string>();
            if (WorldGeneration.world == null) { lines.Add("world 为空"); return lines; }

            var buckets = new Dictionary<long, List<SpriteRenderer>>();
            int coverCount = 0;
            foreach (var sr in UnityEngine.Object.FindObjectsOfType<SpriteRenderer>())
            {
                if (sr == null || sr.sprite == null || !sr.enabled) continue;
                if (IsExcluded(sr.gameObject)) continue;
                if (HazardRunner.IsLightOrEffect(sr)) continue;
                long key = Key(sr.transform.position);
                if (!buckets.TryGetValue(key, out var list)) buckets[key] = list = new List<SpriteRenderer>();
                list.Add(sr);
                coverCount++;
            }

            lines.Add($"全图可遮挡 sprite：{coverCount} 个（掉落物/肢体/陷阱本身已排除）");

            int totalHazards = 0, covered = 0;
            var coverNames = new Dictionary<string, int>();
            var samples = new List<string>();
            var perType = new Dictionary<string, int[]>();

            foreach (var t in AllTypes)
            {
                if (t == typeof(BloodSuckerScript) && !Plugin.CfgLiftBloodSucker.Value) continue;
                var found = UnityEngine.Object.FindObjectsOfType(t);
                foreach (var obj in found)
                {
                    var comp = obj as Component;
                    if (comp == null) continue;
                    var sprite = HazardRunner.MainSprite(comp.gameObject);
                    if (sprite == null) continue;

                    totalHazards++;
                    string typeName = comp.GetType().Name;
                    if (!perType.TryGetValue(typeName, out var acc)) perType[typeName] = acc = new int[2];
                    acc[0]++;

                    var (maxCover, coverName) = MaxCover(buckets, sprite);
                    if (maxCover == int.MinValue) continue;

                    covered++;
                    acc[1]++;
                    coverNames[coverName] = coverNames.TryGetValue(coverName, out int n) ? n + 1 : 1;

                    if (samples.Count < 12)
                        samples.Add($"  {typeName} 被 {coverName} 遮住：order {sprite.sortingOrder} → {Mathf.Min(maxCover + 1, Plugin.CfgMaxLift.Value)}");
                }
            }

            // 按名字识别的生物单独统计（它们没有可直接引用的脚本类型）
            var byName = new Dictionary<string, int[]>();
            foreach (var sr in UnityEngine.Object.FindObjectsOfType<SpriteRenderer>())
            {
                if (sr == null || sr.sprite == null || !sr.enabled) continue;
                string n = sr.transform.root.gameObject.name.ToLowerInvariant();
                if (!n.Contains("(clone)")) continue;
                foreach (var pre in HazardRunner.ExtraEnemyNamePrefixes)
                {
                    if (!n.StartsWith(pre)) continue;
                    if (pre == "bloodsucker" && !Plugin.CfgLiftBloodSucker.Value) break;
                    if (!byName.TryGetValue(pre, out var acc2)) byName[pre] = acc2 = new int[2];
                    acc2[0]++;
                    var (mc, _cn) = MaxCover(buckets, sr);
                    if (mc != int.MinValue) acc2[1]++;
                    break;
                }
            }
            if (byName.Count > 0)
            {
                var parts2 = byName.OrderByDescending(kv => kv.Value[0])
                    .Select(kv => $"{kv.Key} {kv.Value[1]}/{kv.Value[0]}");
                lines.Add("按名字识别的生物：" + string.Join("，", parts2));
            }

            lines.Add($"陷阱+敌人总数：{totalHazards}，其中被遮挡：{covered}" + (totalHazards > 0 ? $"（{(float)covered / totalHazards * 100f:0.0}%）" : ""));

            if (perType.Count > 0)
            {
                var parts = perType.Where(kv => kv.Value[0] > 0)
                    .OrderByDescending(kv => kv.Value[0])
                    .Select(kv => $"{kv.Key} {kv.Value[1]}/{kv.Value[0]}");
                lines.Add("分类：" + string.Join("，", parts));
            }

            if (coverNames.Count > 0)
            {
                var top = coverNames.OrderByDescending(kv => kv.Value).Take(8)
                    .Select(kv => $"{kv.Key}×{kv.Value}");
                lines.Add("遮挡物：" + string.Join("，", top));
            }

            lines.AddRange(samples);
            return lines;
        }

        private static (int order, string name) MaxCover(Dictionary<long, List<SpriteRenderer>> buckets, SpriteRenderer target)
        {
            int maxOrder = int.MinValue;
            string name = null;
            Bounds tb = target.bounds;
            float margin = Plugin.CfgMargin.Value;

            int cx = Mathf.FloorToInt(tb.center.x / CellSize);
            int cy = Mathf.FloorToInt(tb.center.y / CellSize);

            for (int dx = -1; dx <= 1; dx++)
            {
                for (int dy = -1; dy <= 1; dy++)
                {
                    long k = ((long)(cx + dx) << 32) ^ (uint)(cy + dy);
                    if (!buckets.TryGetValue(k, out var list)) continue;
                    foreach (var cover in list)
                    {
                        if (cover == target) continue;
                        if (HazardRunner.IsLightOrEffect(cover)) continue;
                        if (cover.sortingOrder <= target.sortingOrder) continue;
                        Bounds cb = cover.bounds;
                        if (cb.max.x + margin < tb.min.x || cb.min.x - margin > tb.max.x) continue;
                        if (cb.max.y + margin < tb.min.y || cb.min.y - margin > tb.max.y) continue;
                        if (cover.sortingOrder > maxOrder)
                        {
                            maxOrder = cover.sortingOrder;
                            name = cover.gameObject.name;
                        }
                    }
                }
            }
            return (maxOrder, name);
        }

        private static long Key(Vector3 p) => ((long)Mathf.FloorToInt(p.x / CellSize) << 32) ^ (uint)Mathf.FloorToInt(p.y / CellSize);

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
    }
}
