using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using LitJson;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace WeChatWASM
{
    [Serializable]
    public sealed class VatBakerStats
    {
        public bool enabled;
        public int bakedCharacterCount;
        public int bakedVertexCount;
        public int bakedBoneCount;
        public int gpuSkinCount;
        public int vatCount;
        public int bakeFailCount;
        public FailReasonStat[] failReasons;
        public ResourceStat resourceStat = new ResourceStat();
        public ModeResourceStat[] modeResources;
    }

    /// <summary>WXRenderStats public report schema; keep the existing consumer fields stable.</summary>
    [Serializable]
    public sealed class ParticleBakerStats
    {
        public bool enabled;
        public int bakedSystemCount;
        public int maxParticles;
        public int bakeFailCount;
        public FailReasonStat[] failReasons;
        public ResourceStat resourceStat = new ResourceStat();
    }

    /// <summary>Top-level ParticleBaker render_stats envelope. Reader-only.</summary>
    internal sealed class ParticleDocument
    {
        internal string unityVersion;
        internal string renderPipeline;
        internal VatBakerStats vatBaker;
        internal JsonData particleBakerSummary;
        internal BakeTelemetryStore particleStore;
        internal ProjectProfile projectProfile;
    }

    /// <summary>资源体积汇总：总体积、文件数、最大单文件体积。</summary>
    [Serializable]
    public sealed class ResourceStat
    {
        public long totalSizeBytes;
        public int fileCount;
        public long maxFileSizeBytes;
    }

    /// <summary>单种模式产生的资源体积统计（与 Library JSON 里 record.modeResources 同构）。</summary>
    [Serializable]
    public sealed class ModeResourceStat
    {
        public string mode;
        public long totalSizeBytes;
        public int fileCount;
        public long maxFileSizeBytes;
    }

    /// <summary>失败原因分类统计。</summary>
    [Serializable]
    public sealed class FailReasonStat
    {
        public string reason;
        public int count;
    }

    /// <summary>单个后处理效果：具体类型名 + 是否激活。</summary>
    [Serializable]
    public sealed class PostProcessEffectStat
    {
        public string name;
        public bool active;
    }

    /// <summary>单个 RendererFeature：具体类型名 + 是否激活 + 所属渲染器资产。</summary>
    [Serializable]
    public sealed class RenderFeatureStat
    {
        public string name;
        public bool active;
        public string rendererAsset;
    }

    [Serializable]
    public sealed class ProjectProfile
    {
        public string renderPipeline;
        // 渲染管线 UPM 包版本（如 URP 14.0.11）；Built-in 或反查失败时为空
        public string renderPipelineVersion;
        // 粗粒度引擎特性开关（shadows / postProcessing 等），保留兼容旧 schema
        public string[] renderFeatures;
        // 精确枚举：具体启用的后处理效果（如 Bloom / Tonemapping / Vignette）
        public PostProcessEffectStat[] postProcessingEffects;
        // 精确枚举：具体使用的 ScriptableRendererFeature（类型名 + 激活状态 + 所属资产）
        public RenderFeatureStat[] renderFeatureDetails;
        public string uiFramework;
        public bool hasRenderFeature;
    }

    [Serializable]
    public sealed class RenderStatsPayload
    {
        public string unityVersion;
        public string renderPipeline;
        public VatBakerStats vatBaker = new VatBakerStats();
        public ParticleBakerStats particleBaker = new ParticleBakerStats();
        public ProjectProfile projectProfile = new ProjectProfile();
    }

    [Serializable]
    public sealed class BakeTelemetryRecord
    {
        public long timestamp;
        public bool success;
        public string mode;
        public string sourceAssetPath;
        public string sourceAssetGuid;
        public int vertexCount;
        public int boneCount;
        public int clipCount;
        public int particleSlotCount;
        public int maxParticles;
        public int totalFrames;
        public string[] generatedAssetPaths;
        public ModeResourceStat[] modeResources;
        public string failReason;
        public string errorMessage;
    }

    [Serializable]
    public sealed class BakeTelemetryStore
    {
        public int version = 1;
        public int schemaVersion;
        public string pluginVersion;
        public List<BakeTelemetryRecord> records = new List<BakeTelemetryRecord>();
        public List<BakeTelemetryRecord> characters = new List<BakeTelemetryRecord>();
        public List<BakeTelemetryRecord> failEvents = new List<BakeTelemetryRecord>();
    }

    /// <summary>构建期渲染埋点：读取 ParticleBaker summary/VAT Library JSON + 扫描 Assets 汇总渲染画像，产出上报 JSON 字符串。</summary>
    public static class WXRenderStats
    {
        private static string ProjectRoot
        {
            get
            {
                string dataPath = Application.dataPath;
                if (!string.IsNullOrEmpty(dataPath))
                {
                    dataPath = Path.GetFullPath(dataPath).TrimEnd(
                        Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                    var parent = Directory.GetParent(dataPath);
                    if (parent != null) return parent.FullName;
                }
                return Directory.GetCurrentDirectory();
            }
        }

        public static string VatStorePath =>
            Path.Combine(ProjectRoot, "Library", "WxGameVatBakeTelemetry.json");

        public static string ParticleStorePath =>
            Path.Combine(ProjectRoot, "Library", "WxGameParticleBakeTelemetry.json");

        public static string BuildPayloadJson()
        {
            try
            {
                return BuildPayloadJsonCore();
            }
            catch (Exception error)
            {
                Debug.LogWarning("[RenderStats] BuildPayloadJson failed; fallback to empty object.\n" + error);
                return "{}";
            }
        }

        private static string BuildPayloadJsonCore()
        {
            Debug.LogFormat(
                "[RenderStats] BuildPayloadJson start: projectRoot={0}, vatPath={1}, particlePath={2}",
                ProjectRoot, VatStorePath, ParticleStorePath);
            var vatStore = ReadStore(VatStorePath);
            var particleDocument = ReadParticleDocument(ParticleStorePath);
            var particleStore = particleDocument?.particleStore ?? new BakeTelemetryStore();
            Debug.LogFormat(
                "[RenderStats] Inputs: vatExists={0}, particleExists={1}, vatRecords={2}, vatCharacters={3}, vatFailEvents={4}, particleCharacters={5}, particleFailEvents={6}",
                File.Exists(VatStorePath),
                File.Exists(ParticleStorePath),
                vatStore.records.Count,
                vatStore.characters.Count,
                vatStore.failEvents.Count,
                particleStore.characters.Count,
                particleStore.failEvents.Count);
            // 始终以当前构建期实时环境为准，不被历史粒子 JSON 中的过期版本/管线/画像覆盖
            var payload = new RenderStatsPayload
            {
                unityVersion = Application.unityVersion
            };
            FillBakeStats(payload, vatStore, particleStore);
            Debug.LogFormat(
                "[RenderStats] FillBakeStats result: particle enabled={0}, bakedSystemCount={1}, maxParticles={2}, bakeFailCount={3}, resourceBytes={4}, failReasons={5}",
                payload.particleBaker.enabled,
                payload.particleBaker.bakedSystemCount,
                payload.particleBaker.maxParticles,
                payload.particleBaker.bakeFailCount,
                payload.particleBaker.resourceStat != null
                    ? payload.particleBaker.resourceStat.totalSizeBytes : 0,
                payload.particleBaker.failReasons != null
                    ? payload.particleBaker.failReasons.Length : 0);
            if (!payload.vatBaker.enabled &&
                particleDocument?.vatBaker != null &&
                HasVatData(particleDocument.vatBaker))
            {
                payload.vatBaker = particleDocument.vatBaker;
            }
            FillProjectProfile(payload, null);
            // 输出精简紧凑单行 JSON：公共字段与 pp/vb 使用短键名（值如 URP/UGUI/postProcessing 保持原样），
            // vb 严格限制 <= 400 B（UTF-8），particleBaker 旧字段保持不变，summary 作为新增字段上报。
            string json = BuildCompactPayloadJson(
                payload, vatStore, particleDocument?.particleBakerSummary);
            Debug.LogFormat(
                "[RenderStats] BuildPayloadJson end: length={0}, bytes={1}, unity={2}, pipeline={3}",
                json.Length,
                Encoding.UTF8.GetByteCount(json),
                payload.unityVersion ?? "<missing>",
                payload.renderPipeline ?? "<missing>");
            if (json.Length <= 4096)
                Debug.Log("[RenderStats] payload=" + json);
            else
                Debug.LogWarning("[RenderStats] payload omitted from log: length=" + json.Length);
            return json;
        }

        private const int CompactSchemaVersion = 2;
        private const int VatCompactMaxBytes = 400;
        private const int VatCompactMaxFailGroups = 20;
        private const int PayloadTupleMegabytesIndex = 3;
        private const int AtlasTupleMegabytesIndex = 2;

        // Wire-stable IDs matching WxGame.SkinningGpuBaker.Editor.VatBakeFailReason (0..28).
        private static readonly Dictionary<string, int> VatFailReasonIds =
            new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
            {
                { "Unknown", 0 },
                { "Animator_TooManyLayers", 1 },
                { "Animator_AdditiveLayer", 2 },
                { "Animator_BaseLayerAvatarMask", 3 },
                { "Animator_AvatarMaskMultiSplit", 4 },
                { "Animator_AvatarMaskBoneLimit", 5 },
                { "Animator_BlendTreeTypeUnsupported", 6 },
                { "Animator_NestedBlendTree", 7 },
                { "Animator_MirrorUnsupported", 8 },
                { "Animator_FootIKUnsupported", 9 },
                { "Animator_AnyStateExitUnsupported", 10 },
                { "Animator_MissingController", 11 },
                { "Shader_ShaderGraphOrNonHLSL", 12 },
                { "Shader_CGProgramUnsupported", 13 },
                { "Shader_SurfaceUnsupported", 14 },
                { "Shader_IncludeOrSyntaxUnsupported", 15 },
                { "Mesh_NoSkinnedMesh", 16 },
                { "Mesh_Over4BoneWeights", 17 },
                { "Mesh_ZeroBoneWeight", 18 },
                { "Mesh_BoneBindPoseMismatch", 19 },
                { "Mesh_IncompleteVertexData", 20 },
                { "Prefab_VariantUnsupported", 21 },
                { "Prefab_StructureConflict", 22 },
                { "Clip_NoAnimationClips", 23 },
                { "RootMotion_InvalidTarget", 24 },
                { "Attachment_InvalidTarget", 25 },
                { "Texture_LimitOrFormatUnsupported", 26 },
                { "IO_AssetSaveFailed", 27 },
                { "Flow_UserCancelled", 28 },
            };

        private static string BuildCompactPayloadJson(
            RenderStatsPayload payload,
            BakeTelemetryStore vatStore,
            JsonData particleBakerSummary)
        {
            string vbJson = BuildCompactVatJson(payload.vatBaker, vatStore);
            string particleJson = BuildParticleBakerJson(
                payload.particleBaker ?? new ParticleBakerStats(),
                particleBakerSummary);
            string ppJson = BuildCompactProjectProfileJson(payload.projectProfile);

            var sb = new StringBuilder(512);
            sb.Append("{\"sv\":").Append(CompactSchemaVersion);
            sb.Append(",\"u\":").Append(JsonString(payload.unityVersion));
            sb.Append(",\"rp\":").Append(JsonString(payload.renderPipeline));
            sb.Append(",\"vb\":").Append(vbJson);
            sb.Append(",\"particleBaker\":").Append(particleJson);
            sb.Append(",\"pp\":").Append(ppJson);
            sb.Append('}');
            return sb.ToString();
        }

        private static string BuildParticleBakerJson(
            ParticleBakerStats stats,
            JsonData summary)
        {
            JsonData result = JsonMapper.ToObject(
                JsonUtility.ToJson(stats, false));
            if (summary == null || !summary.IsObject) return result.ToJson();

            result["summary"] = summary;
            return result.ToJson();
        }

        private static string BuildCompactVatJson(
            VatBakerStats vatStats,
            BakeTelemetryStore vatStore)
        {
            if (vatStats == null || !vatStats.enabled)
                return "{\"e\":0}";

            SplitStoreRecords(vatStore ?? new BakeTelemetryStore(), out var vatOk, out var vatFail);

            int[] modeCounts = new int[3];
            long[] modeTotalBytes = new long[3];
            int[] modeFileCounts = new int[3];
            long[] modeMaxBytes = new long[3];
            long totalVtx = 0;
            long totalBones = 0;
            long totalClips = 0;
            long totalFrames = 0;

            if (vatOk.Count > 0 || vatFail.Count > 0)
            {
                for (int i = 0; i < vatOk.Count; i++)
                {
                    var rec = vatOk[i];
                    if (rec == null) continue;
                    int modeId = ResolveVatModeId(rec.mode);
                    modeCounts[modeId]++;
                    totalVtx += rec.vertexCount;
                    totalBones += rec.boneCount;
                    totalClips += rec.clipCount;
                    totalFrames += rec.totalFrames;
                    if (rec.modeResources != null)
                    {
                        for (int j = 0; j < rec.modeResources.Length; j++)
                        {
                            var res = rec.modeResources[j];
                            if (res == null) continue;
                            int resMode = ResolveVatModeId(res.mode);
                            modeTotalBytes[resMode] += res.totalSizeBytes;
                            modeFileCounts[resMode] += res.fileCount;
                            if (res.maxFileSizeBytes > modeMaxBytes[resMode])
                                modeMaxBytes[resMode] = res.maxFileSizeBytes;
                        }
                    }
                }
            }
            else
            {
                // Fallback when populated via particleDocument.vatBaker rather than vatStore.
                modeCounts[0] = vatStats.vatCount;
                modeCounts[1] = vatStats.gpuSkinCount;
                totalVtx = vatStats.bakedVertexCount;
                totalBones = vatStats.bakedBoneCount;
                if (vatStats.modeResources != null)
                {
                    for (int j = 0; j < vatStats.modeResources.Length; j++)
                    {
                        var res = vatStats.modeResources[j];
                        if (res == null) continue;
                        int resMode = ResolveVatModeId(res.mode);
                        modeTotalBytes[resMode] += res.totalSizeBytes;
                        modeFileCounts[resMode] += res.fileCount;
                        if (res.maxFileSizeBytes > modeMaxBytes[resMode])
                            modeMaxBytes[resMode] = res.maxFileSizeBytes;
                    }
                }
            }

            int failTotal = vatFail.Count > 0 ? vatFail.Count : vatStats.bakeFailCount;
            string pv = vatStore != null && !string.IsNullOrEmpty(vatStore.pluginVersion)
                ? vatStore.pluginVersion
                : "0.5.0";
            if (pv.Length > 16)
                pv = pv.Substring(0, 16);
            int schemaVer = vatStore != null && vatStore.schemaVersion > 0
                ? vatStore.schemaVersion
                : 2;

            var prefix = new StringBuilder(200);
            prefix.Append("{\"e\":1,\"v\":").Append(schemaVer);
            prefix.Append(",\"pv\":").Append(JsonString(pv));
            prefix.Append(",\"c\":[").Append(modeCounts[0]).Append(',').Append(modeCounts[1]).Append(',').Append(modeCounts[2]).Append(']');
            prefix.Append(",\"m\":[").Append(totalVtx).Append(',').Append(totalBones).Append(',').Append(totalClips).Append(',').Append(totalFrames).Append(']');
            prefix.Append(",\"r\":[");
            for (int m = 0; m < 3; m++)
            {
                if (m > 0) prefix.Append(',');
                prefix.Append('[')
                    .Append(BytesToKilobytes(modeTotalBytes[m])).Append(',')
                    .Append(modeFileCounts[m]).Append(',')
                    .Append(BytesToKilobytes(modeMaxBytes[m])).Append(']');
            }
            prefix.Append("],\"fc\":").Append(failTotal).Append(",\"fr\":[");

            const string suffix = "]}";
            string prefixStr = prefix.ToString();
            int remainingBytes = VatCompactMaxBytes -
                Encoding.UTF8.GetByteCount(prefixStr) -
                Encoding.UTF8.GetByteCount(suffix);

            // 方式 A：按 (reasonId, modeId) 聚合计数 [[reasonId, modeId, count], ...]，按 count 降序裁剪。
            var failGroupMap = new Dictionary<long, int>();
            if (vatFail.Count > 0)
            {
                for (int i = 0; i < vatFail.Count; i++)
                {
                    var rec = vatFail[i];
                    if (rec == null) continue;
                    int reasonId = ResolveVatFailReasonId(rec.failReason);
                    int modeId = ResolveVatModeId(rec.mode);
                    long key = ((long)reasonId << 8) | (uint)modeId;
                    failGroupMap.TryGetValue(key, out int cur);
                    failGroupMap[key] = cur + 1;
                }
            }
            else if (vatStats.failReasons != null)
            {
                for (int i = 0; i < vatStats.failReasons.Length; i++)
                {
                    var fr = vatStats.failReasons[i];
                    if (fr == null || fr.count <= 0) continue;
                    int reasonId = ResolveVatFailReasonId(fr.reason);
                    long key = ((long)reasonId << 8);
                    failGroupMap.TryGetValue(key, out int cur);
                    failGroupMap[key] = cur + fr.count;
                }
            }

            var sortedGroups = failGroupMap
                .Select(kv => new
                {
                    ReasonId = (int)(kv.Key >> 8),
                    ModeId = (int)(kv.Key & 0xFF),
                    Count = kv.Value
                })
                .OrderByDescending(x => x.Count)
                .ThenBy(x => x.ReasonId)
                .ThenBy(x => x.ModeId)
                .Take(VatCompactMaxFailGroups)
                .ToList();

            var frSb = new StringBuilder(128);
            int usedBytes = 0;
            for (int i = 0; i < sortedGroups.Count; i++)
            {
                var g = sortedGroups[i];
                string item = string.Format(
                    CultureInfo.InvariantCulture,
                    "[{0},{1},{2}]",
                    g.ReasonId,
                    g.ModeId,
                    g.Count);
                int itemBytes = Encoding.UTF8.GetByteCount(item) + (frSb.Length > 0 ? 1 : 0);
                if (usedBytes + itemBytes > remainingBytes)
                    break;
                if (frSb.Length > 0) frSb.Append(',');
                frSb.Append(item);
                usedBytes += itemBytes;
            }

            return prefixStr + frSb.ToString() + suffix;
        }

        private static string BuildCompactProjectProfileJson(ProjectProfile profile)
        {
            if (profile == null)
                return "{}";

            var sb = new StringBuilder(200);
            sb.Append("{\"v\":").Append(JsonString(profile.renderPipelineVersion));

            sb.Append(",\"f\":[");
            if (profile.renderFeatures != null)
            {
                for (int i = 0; i < profile.renderFeatures.Length; i++)
                {
                    if (i > 0) sb.Append(',');
                    sb.Append(JsonString(profile.renderFeatures[i]));
                }
            }
            sb.Append(']');

            sb.Append(",\"pe\":[");
            if (profile.postProcessingEffects != null)
            {
                bool first = true;
                for (int i = 0; i < profile.postProcessingEffects.Length; i++)
                {
                    var eff = profile.postProcessingEffects[i];
                    if (eff == null) continue;
                    if (!first) sb.Append(',');
                    first = false;
                    sb.Append("{\"n\":").Append(JsonString(eff.name))
                        .Append(",\"a\":").Append(eff.active ? 1 : 0).Append('}');
                }
            }
            sb.Append(']');

            sb.Append(",\"fd\":[");
            if (profile.renderFeatureDetails != null)
            {
                bool first = true;
                for (int i = 0; i < profile.renderFeatureDetails.Length; i++)
                {
                    var feat = profile.renderFeatureDetails[i];
                    if (feat == null) continue;
                    if (!first) sb.Append(',');
                    first = false;
                    sb.Append("{\"n\":").Append(JsonString(feat.name))
                        .Append(",\"a\":").Append(feat.active ? 1 : 0)
                        .Append(",\"r\":").Append(JsonString(feat.rendererAsset)).Append('}');
                }
            }
            sb.Append(']');

            sb.Append(",\"ui\":").Append(JsonString(profile.uiFramework));
            sb.Append(",\"hf\":").Append(profile.hasRenderFeature ? 1 : 0);
            sb.Append('}');
            return sb.ToString();
        }

        private static int ResolveVatModeId(string mode)
        {
            if (string.IsNullOrEmpty(mode)) return 0;
            if (mode.IndexOf("skinningData", StringComparison.OrdinalIgnoreCase) >= 0) return 1;
            if (mode.IndexOf("liveGpuSkinning", StringComparison.OrdinalIgnoreCase) >= 0) return 2;
            return 0;
        }

        private static int ResolveVatFailReasonId(string reason)
        {
            if (string.IsNullOrEmpty(reason)) return 0;
            return VatFailReasonIds.TryGetValue(reason.Trim(), out int id) ? id : 0;
        }

        private static long BytesToKilobytes(long bytes)
        {
            if (bytes <= 0) return 0;
            return (bytes + 512L) / 1024L;
        }

        private static string JsonString(string value)
        {
            if (string.IsNullOrEmpty(value))
                return "\"\"";
            var sb = new StringBuilder(value.Length + 2);
            sb.Append('"');
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\b': sb.Append("\\b"); break;
                    case '\f': sb.Append("\\f"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    case '\u2028': sb.Append("\\u2028"); break;
                    case '\u2029': sb.Append("\\u2029"); break;
                    default:
                        if (c < 0x20)
                            sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        else
                            sb.Append(c);
                        break;
                }
            }
            sb.Append('"');
            return sb.ToString();
        }

        private static BakeTelemetryStore ReadStore(string path)
        {
            try
            {
                if (!File.Exists(path)) return new BakeTelemetryStore();
                var store = JsonUtility.FromJson<BakeTelemetryStore>(
                    File.ReadAllText(path));
                if (store == null) store = new BakeTelemetryStore();
                // JsonUtility 对缺失字段不会执行字段初始化，列表字段可能为 null，需补默认值
                if (store.records == null)
                    store.records = new List<BakeTelemetryRecord>();
                if (store.characters == null)
                    store.characters = new List<BakeTelemetryRecord>();
                if (store.failEvents == null)
                    store.failEvents = new List<BakeTelemetryRecord>();
                return store;
            }
            catch (Exception error)
            {
                Debug.LogWarning("[RenderStats] Failed to read VAT telemetry: " + path + "\n" + error);
                return new BakeTelemetryStore();
            }
        }

        private static void SplitStoreRecords(
            BakeTelemetryStore store,
            out List<BakeTelemetryRecord> okRecords,
            out List<BakeTelemetryRecord> failRecords)
        {
            if (store == null)
            {
                okRecords = new List<BakeTelemetryRecord>();
                failRecords = new List<BakeTelemetryRecord>();
                return;
            }
            if (store.schemaVersion >= 2 ||
                store.characters.Count > 0 ||
                store.failEvents.Count > 0)
            {
                okRecords = store.characters.Where(r => r != null).ToList();
                failRecords = store.failEvents.Where(r => r != null).ToList();
            }
            else
            {
                okRecords = store.records.Where(r => r != null && r.success).ToList();
                failRecords = store.records.Where(r => r != null && !r.success).ToList();
            }
        }

        private static void FillBakeStats(
            RenderStatsPayload payload,
            BakeTelemetryStore vatStore,
            BakeTelemetryStore particleStore)
        {
            SplitStoreRecords(vatStore, out var vatOk, out var vatFail);

            payload.vatBaker.enabled = vatOk.Count > 0 || vatFail.Count > 0;
            payload.vatBaker.bakedCharacterCount = vatOk.Count;
            payload.vatBaker.bakedVertexCount = (int)Math.Min(int.MaxValue, vatOk.Sum(r => (long)Math.Max(0, r.vertexCount)));
            payload.vatBaker.bakedBoneCount = (int)Math.Min(int.MaxValue, vatOk.Sum(r => (long)Math.Max(0, r.boneCount)));
            payload.vatBaker.gpuSkinCount = vatOk.Count(r =>
                r.mode != null &&
                (r.mode.Contains("skinningData") || r.mode.Contains("liveGpuSkinning")));
            payload.vatBaker.vatCount = vatOk.Count(r =>
                r.mode != null && r.mode.Contains("vertexData"));
            payload.vatBaker.bakeFailCount = vatFail.Count;
            payload.vatBaker.failReasons = AggregateFailReasons(vatFail);

            var vatResources = vatOk
                .SelectMany(r => r.modeResources ?? Array.Empty<ModeResourceStat>())
                .Where(m => m != null)
                .ToList();
            payload.vatBaker.resourceStat = AggregateResourceStat(vatResources);
            payload.vatBaker.modeResources = AggregateModeResources(vatResources);

            SplitStoreRecords(particleStore, out var particleOk, out var particleFail);
            payload.particleBaker.enabled = particleOk.Count > 0 || particleFail.Count > 0;
            payload.particleBaker.bakedSystemCount = particleOk.Count;
            payload.particleBaker.maxParticles = particleOk.Count > 0
                ? particleOk.Max(r => r.maxParticles) : 0;
            payload.particleBaker.bakeFailCount = particleFail.Count;
            payload.particleBaker.failReasons = AggregateFailReasons(particleFail);
            var particleResources = particleOk
                .SelectMany(r => r.modeResources ?? Array.Empty<ModeResourceStat>())
                .Where(m => m != null)
                .ToList();
            payload.particleBaker.resourceStat =
                AggregateResourceStat(particleResources);
        }

        private static ParticleDocument ReadParticleDocument(string path)
        {
            if (!File.Exists(path))
            {
                Debug.LogWarning("[RenderStats] ParticleBaker file not found: " + path);
                return null;
            }

            try
            {
                var document = JsonMapper.ToObject(File.ReadAllText(path));
                if (document == null || !document.IsObject)
                {
                    Debug.LogWarning("[RenderStats] ParticleBaker file is not a JSON object: " + path);
                    return null;
                }

                int schemaVersion = ReadInt(document, "schemaVersion");
                string eventName = ReadString(document, "eventName");
                string documentKind = ReadString(document, "documentKind");
                string convertPluginVersion = ReadString(document, "convertPluginVersion");
                if (!string.Equals(documentKind, "particleBakeSummary", StringComparison.Ordinal))
                {
                    Debug.LogWarning("[RenderStats] Unexpected ParticleBaker documentKind=" +
                        (documentKind ?? "<missing>") + " path=" + path);
                    return null;
                }

                if (!string.Equals(eventName, "render_stats", StringComparison.Ordinal))
                {
                    Debug.LogWarning("[RenderStats] Unexpected ParticleBaker eventName=" +
                        (eventName ?? "<missing>") + " path=" + path);
                }

                var particle = GetNode(document, "particleBaker");
                if (particle == null || !particle.IsObject)
                {
                    Debug.LogWarning("[RenderStats] Missing particleBaker object: " + path);
                }

                var result = new ParticleDocument
                {
                    unityVersion = ReadString(document, "unityVersion"),
                    renderPipeline = ReadString(document, "renderPipeline"),
                    vatBaker = ReadObject<VatBakerStats>(document, "vatBaker"),
                    particleBakerSummary = particle,
                    particleStore = ToParticleStore(particle),
                    projectProfile = ReadObject<ProjectProfile>(document, "projectProfile")
                };

                JsonData compatibility = GetAliasedNode(
                    particle, "c", "compatibility");
                JsonData codes = GetAliasedNode(compatibility, "k", "codes");
                JsonData baked = GetAliasedNode(particle, "d", "baked");
                Debug.LogFormat(
                    "[RenderStats] ParticleBaker document loaded: path={0}, schema={1}, event={2}, kind={3}, convert={4}, unity={5}, pipeline={6}, status={7}, bakeable={8}, baked={9}, topN={10}, details={11}, compatWarnings={12}, compatFailed={13}, compatCodes={14}",
                    path,
                    schemaVersion,
                    eventName ?? "<missing>",
                    documentKind,
                    string.IsNullOrEmpty(convertPluginVersion) ? "<empty>" : convertPluginVersion,
                    result.unityVersion ?? "<missing>",
                    result.renderPipeline ?? "<missing>",
                    ReadStringAliased(particle, "st", "status") ?? "<missing>",
                    ReadIntAliased(particle, "b", "bakeablePrefabCount"),
                    ReadIntAliased(particle, "n", "bakedPrefabCount"),
                    ReadIntAliased(particle, "t", "topN"),
                    baked != null && baked.IsArray ? baked.Count : 0,
                    ReadIntAliased(compatibility, "w", "warnings"),
                    ReadIntAliased(compatibility, "f", "failed"),
                    codes != null && codes.IsObject ? codes.Keys.Count : 0);
                return result;
            }
            catch (Exception error)
            {
                Debug.LogWarning("[RenderStats] Failed to read ParticleBaker: " +
                    path + "\n" + error);
                return null;
            }
        }

        private static T ReadObject<T>(JsonData document, string key) where T : class
        {
            var node = GetNode(document, key);
            if (node == null || !node.IsObject) return null;
            return JsonMapper.ToObject<T>(node.ToJson());
        }

        private static BakeTelemetryStore ToParticleStore(JsonData particle)
        {
            var result = new BakeTelemetryStore { schemaVersion = 2 };
            if (particle == null || !particle.IsObject)
            {
                Debug.LogWarning("[RenderStats] ToParticleStore: particleBaker is missing");
                return result;
            }

            int bakedCount = ReadIntAliased(
                particle, "n", "bakedPrefabCount");
            JsonData baked = GetAliasedNode(particle, "d", "baked");
            if (bakedCount <= 0 && baked != null && baked.IsArray) bakedCount = baked.Count;
            for (int i = 0; i < bakedCount; i++)
            {
                JsonData prefab = baked != null && baked.IsArray && i < baked.Count
                    ? baked[i] : null;
                var record = new BakeTelemetryRecord
                {
                    success = true,
                    modeResources = Array.Empty<ModeResourceStat>()
                };
                if (prefab != null && prefab.IsObject)
                {
                    record.sourceAssetPath = ReadString(prefab, "n");
                    record.particleSlotCount = ReadInt(prefab, "pc");
                    record.maxParticles = record.particleSlotCount;
                    record.totalFrames = ReadInt(prefab, "f");
                    record.modeResources = ToModeResources(prefab);
                }
                result.characters.Add(record);
            }

            JsonData compatibility = GetAliasedNode(
                particle, "c", "compatibility");
            int failCount = ReadIntAliased(compatibility, "f", "failed");
            string failReason = ReadStringAliased(
                compatibility, "st", "status");
            if (string.IsNullOrEmpty(failReason)) failReason = "ParticleBaker";
            for (int i = 0; i < failCount; i++)
            {
                result.failEvents.Add(new BakeTelemetryRecord
                {
                    success = false,
                    failReason = failReason
                });
            }
            JsonData codes = GetAliasedNode(compatibility, "k", "codes");
            Debug.LogFormat(
                "[RenderStats] ToParticleStore: bakedPrefabCount={0}, bakedDetails={1}, characters={2}, failEvents={3}, topN={4}, warnings={5}, failed={6}, codes={7}",
                bakedCount,
                baked != null && baked.IsArray ? baked.Count : 0,
                result.characters.Count,
                result.failEvents.Count,
                ReadIntAliased(particle, "t", "topN"),
                ReadIntAliased(compatibility, "w", "warnings"),
                failCount,
                codes != null && codes.IsObject ? codes.Keys.Count : 0);
            return result;
        }

        private static ModeResourceStat[] ToModeResources(JsonData prefab)
        {
            var result = new List<ModeResourceStat>();
            AddTextureMode(result, "payload", GetNode(prefab, "p"));
            AddTextureMode(result, "trail", GetNode(prefab, "tr"));
            JsonData materials = GetNode(prefab, "m");
            if (materials != null && materials.IsArray)
            {
                for (int i = 0; i < materials.Count; i++)
                {
                    JsonData material = materials[i];
                    if (material == null) continue;
                    JsonData atlases = material.IsObject
                        ? GetNode(material, "a")
                        : material;
                    if (atlases == null || !atlases.IsArray) continue;
                    for (int j = 0; j < atlases.Count; j++)
                    {
                        JsonData atlas = atlases[j];
                        if (atlas == null ||
                            !(atlas.IsObject || atlas.IsArray)) continue;
                        long bytes = ReadTextureBytes(
                            atlas, AtlasTupleMegabytesIndex);
                        result.Add(new ModeResourceStat
                        {
                            mode = "atlas",
                            totalSizeBytes = bytes,
                            fileCount = 1,
                            maxFileSizeBytes = bytes
                        });
                    }
                }
            }
            return result.ToArray();
        }

        private static void AddTextureMode(
            List<ModeResourceStat> result, string mode, JsonData textures)
        {
            if (textures == null || !textures.IsArray) return;
            for (int i = 0; i < textures.Count; i++)
            {
                JsonData texture = textures[i];
                if (texture == null ||
                    !(texture.IsObject || texture.IsArray)) continue;
                long bytes = ReadTextureBytes(
                    texture, PayloadTupleMegabytesIndex);
                result.Add(new ModeResourceStat
                {
                    mode = mode,
                    totalSizeBytes = bytes,
                    fileCount = 1,
                    maxFileSizeBytes = bytes
                });
            }
        }

        private static long ReadTextureBytes(
            JsonData texture, int tupleMegabytesIndex)
        {
            double megabytes = texture.IsArray
                ? ReadDoubleAt(texture, tupleMegabytesIndex)
                : ReadDouble(texture, "b");
            return MegabytesToBytes(megabytes);
        }

        private static long MegabytesToBytes(double megabytes)
        {
            if (double.IsNaN(megabytes) || double.IsInfinity(megabytes) || megabytes <= 0d)
                return 0L;
            return (long)Math.Round(megabytes * 1024d * 1024d);
        }

        private static JsonData GetNode(JsonData node, string key)
        {
            if (node == null || !node.IsObject || !node.ContainsKey(key)) return null;
            return node[key];
        }

        private static JsonData GetAliasedNode(
            JsonData node, string key, string legacyKey)
        {
            JsonData value = GetNode(node, key);
            return value ?? GetNode(node, legacyKey);
        }

        private static JsonData GetIndex(JsonData node, int index)
        {
            if (node == null || !node.IsArray || index < 0 || index >= node.Count)
                return null;
            return node[index];
        }

        private static int ReadInt(JsonData node, string key, int fallback = 0)
        {
            var value = GetNode(node, key);
            if (value == null || value.IsObject || value.IsArray) return fallback;
            return int.TryParse(value.ToString(), NumberStyles.Integer,
                CultureInfo.InvariantCulture, out int result) ? result : fallback;
        }

        private static int ReadIntAliased(
            JsonData node, string key, string legacyKey, int fallback = 0)
        {
            if (GetNode(node, key) == null)
                return ReadInt(node, legacyKey, fallback);
            return ReadInt(node, key, fallback);
        }

        private static double ReadDouble(JsonData node, string key, double fallback = 0d)
        {
            var value = GetNode(node, key);
            if (value == null || value.IsObject || value.IsArray) return fallback;
            return double.TryParse(value.ToString(), NumberStyles.Float,
                CultureInfo.InvariantCulture, out double result) ? result : fallback;
        }

        private static double ReadDoubleAt(
            JsonData node, int index, double fallback = 0d)
        {
            JsonData value = GetIndex(node, index);
            if (value == null || value.IsObject || value.IsArray) return fallback;
            return double.TryParse(value.ToString(), NumberStyles.Float,
                CultureInfo.InvariantCulture, out double result) ? result : fallback;
        }

        private static string ReadString(JsonData node, string key)
        {
            var value = GetNode(node, key);
            if (value == null || value.IsObject || value.IsArray) return null;
            return value.ToString();
        }

        private static string ReadStringAliased(
            JsonData node, string key, string legacyKey)
        {
            string value = ReadString(node, key);
            return string.IsNullOrEmpty(value) ? ReadString(node, legacyKey) : value;
        }

        private static bool HasVatData(VatBakerStats vat)
        {
            if (vat == null) return false;
            return vat.enabled ||
                vat.bakedCharacterCount > 0 ||
                vat.bakedVertexCount > 0 ||
                vat.bakedBoneCount > 0 ||
                vat.gpuSkinCount > 0 ||
                vat.vatCount > 0 ||
                vat.bakeFailCount > 0 ||
                (vat.resourceStat != null && vat.resourceStat.totalSizeBytes > 0) ||
                (vat.failReasons != null && vat.failReasons.Length > 0) ||
                (vat.modeResources != null && vat.modeResources.Length > 0);
        }

        private static bool HasProjectProfile(ProjectProfile profile)
        {
            if (profile == null) return false;
            return !string.IsNullOrEmpty(profile.renderPipeline) ||
                (profile.renderFeatures != null && profile.renderFeatures.Length > 0) ||
                (profile.postProcessingEffects != null && profile.postProcessingEffects.Length > 0) ||
                (profile.renderFeatureDetails != null && profile.renderFeatureDetails.Length > 0) ||
                !string.IsNullOrEmpty(profile.uiFramework) ||
                profile.hasRenderFeature;
        }

        private static FailReasonStat[] AggregateFailReasons(
            List<BakeTelemetryRecord> failRecords)
        {
            return failRecords
                .GroupBy(r => string.IsNullOrEmpty(r.failReason)
                    ? "Unknown" : r.failReason)
                .Select(g => new FailReasonStat
                {
                    reason = g.Key,
                    count = g.Count()
                })
                .ToArray();
        }

        private static ResourceStat AggregateResourceStat(
            List<ModeResourceStat> items)
        {
            return new ResourceStat
            {
                totalSizeBytes = items.Sum(i => i.totalSizeBytes),
                fileCount = items.Sum(i => i.fileCount),
                maxFileSizeBytes = items.Count > 0
                    ? items.Max(i => i.maxFileSizeBytes) : 0
            };
        }

        private static ModeResourceStat[] AggregateModeResources(
            List<ModeResourceStat> items)
        {
            return items
                .GroupBy(i => i.mode)
                .Select(g => new ModeResourceStat
                {
                    mode = g.Key,
                    totalSizeBytes = g.Sum(i => i.totalSizeBytes),
                    fileCount = g.Sum(i => i.fileCount),
                    maxFileSizeBytes = g.Max(i => i.maxFileSizeBytes)
                })
                .ToArray();
        }

        private static void FillProjectProfile(RenderStatsPayload payload, ProjectProfile supplied = null)
        {
            if (HasProjectProfile(supplied))
            {
                payload.projectProfile = supplied;
                payload.renderPipeline = string.IsNullOrEmpty(supplied.renderPipeline)
                    ? ResolveRenderPipeline() : supplied.renderPipeline;
                return;
            }

            var profile = payload.projectProfile;
            string pipeline = ResolveRenderPipeline();
            profile.renderPipeline = pipeline;
            payload.renderPipeline = pipeline;
            profile.renderPipelineVersion = ResolveRenderPipelineVersion();

            // 精确枚举：具体后处理效果 + 具体 render feature
            var postEffects = DetectPostProcessingEffects();
            profile.postProcessingEffects = postEffects;
            var renderFeatures = DetectRenderFeatures();
            profile.renderFeatureDetails = renderFeatures;
            profile.hasRenderFeature = renderFeatures.Length > 0;

            // 粗粒度引擎特性开关（保留兼容旧 schema）
            var features = new List<string>();
            if (QualitySettings.shadows != ShadowQuality.Disable)
                features.Add("shadows");
            if (postEffects.Length > 0)
                features.Add("postProcessing");
            profile.renderFeatures = features.ToArray();

            // 扫描 prefab 判定 UI 框架
            ScanPrefabs(profile);
        }

        private static string ResolveRenderPipeline()
        {
            var rp = GraphicsSettings.currentRenderPipeline;
            if (rp != null)
            {
                string n = rp.GetType().Name;
                if (n.Contains("Universal")) return "URP";
                if (n.Contains("HighDefinition")) return "HDRP";
                return n;
            }
            return "Built-in";
        }

        /// <summary>
        /// 取当前渲染管线所属 UPM 包的版本（如 URP 14.0.11）。
        /// 用运行时类型的 Assembly 反查 PackageInfo，避免对 URP/HDRP 程序集的硬依赖。
        /// 反查失败时回退读 Packages/manifest.json；Built-in 返回空串。
        /// </summary>
        private static string ResolveRenderPipelineVersion()
        {
            var rp = GraphicsSettings.currentRenderPipeline;
            if (rp == null) return string.Empty;

#if UNITY_2019_2_OR_NEWER
            try
            {
                var pkg = UnityEditor.PackageManager.PackageInfo
                    .FindForAssembly(rp.GetType().Assembly);
                if (pkg != null && !string.IsNullOrEmpty(pkg.version))
                    return pkg.version;
            }
            catch (Exception)
            {
                // 低版本 Unity 或非包形态安装时反查可能失败，走下面的兜底
            }
#endif

            try
            {
                string manifest = Path.Combine(ProjectRoot, "Packages", "manifest.json");
                if (!File.Exists(manifest)) return string.Empty;
                string content = File.ReadAllText(manifest, Encoding.UTF8);
                string rpTypeName = rp.GetType().Name;
                string pkgName = rpTypeName.Contains("HighDefinition")
                    ? "com\\.unity\\.render-pipelines\\.high-definition"
                    : rpTypeName.Contains("Lightweight")
                        ? "com\\.unity\\.render-pipelines\\.lightweight"
                        : "com\\.unity\\.render-pipelines\\.universal";
                var mc = Regex.Match(content,
                    "\"" + pkgName + "\"\\s*:\\s*\"([^\"]+)\"");
                return mc.Success ? mc.Groups[1].Value : string.Empty;
            }
            catch (Exception)
            {
                return string.Empty;
            }
        }

        private static readonly string[] AssetsSearchFolders = { "Assets" };

        /// <summary>
        /// 精确枚举工程启用的后处理效果：扫描 Assets/ 下所有 VolumeProfile 资产，
        /// 收集其 VolumeComponent 的具体类型名（如 Bloom / Tonemapping / Vignette）。
        /// 同名 override 只要在任一 Volume 中激活即记为 active。
        /// </summary>
        private static PostProcessEffectStat[] DetectPostProcessingEffects()
        {
            var seen = new Dictionary<string, PostProcessEffectStat>();

            foreach (string guid in AssetDatabase.FindAssets("t:VolumeProfile", AssetsSearchFolders))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (string.IsNullOrEmpty(path)) continue;
                var profile = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(path);
                CollectVolumeProfileEffects(profile, seen);
            }

            return seen.Values
                .OrderBy(e => e.name, StringComparer.Ordinal)
                .ToArray();
        }

        private static void CollectVolumeProfileEffects(
            UnityEngine.Object profile, Dictionary<string, PostProcessEffectStat> seen)
        {
            if (profile == null) return;

            // 反射读取 VolumeProfile.components，避免对 URP/SRP Core 程序集的硬依赖
            var components = ReadMember(profile, "components")
                as System.Collections.IEnumerable;
            if (components == null) return;

            foreach (var comp in components)
            {
                if (comp == null) continue;
                // comp 为非泛型 IEnumerable 的元素（object），需转成 UnityEngine.Object
                // 才能走 Unity 的 fake-null 语义，剔除已销毁的 VolumeComponent
                var unityComp = comp as UnityEngine.Object;
                if (unityComp == null) continue;
                string name = comp.GetType().Name;
                if (!seen.TryGetValue(name, out var stat))
                {
                    stat = new PostProcessEffectStat { name = name, active = false };
                    seen[name] = stat;
                }
                // VolumeComponent.active 在不同版本可能是字段或属性，统一兼容读取
                object activeObj = ReadMember(comp, "active");
                if (activeObj is bool)
                    stat.active |= (bool)activeObj;
            }
        }

        /// <summary>
        /// 反射读取实例上的 public 字段/属性，避免对 URP/SRP Core 程序集的硬依赖。
        /// 仅用于构建期资产扫描，读取失败时返回 null 由调用方降级处理。
        /// </summary>
        private static object ReadMember(object target, string memberName)
        {
            if (target == null) return null;
            const BindingFlags flags = BindingFlags.Public | BindingFlags.Instance;
            var field = target.GetType().GetField(memberName, flags);
            if (field != null) return field.GetValue(target);
            var prop = target.GetType().GetProperty(memberName, flags);
            if (prop != null && prop.GetIndexParameters().Length == 0)
                return prop.GetValue(target, null);
            return null;
        }

        /// <summary>
        /// 精确枚举工程使用的 ScriptableRendererFeature：
        /// 返回每个 feature 的具体类型名、是否激活、以及所属渲染器资产。
        /// </summary>
        private static RenderFeatureStat[] DetectRenderFeatures()
        {
            var list = new List<RenderFeatureStat>();

            // 1) 独立 RendererFeature 资产（自定义 Feature 常以 .asset 独立存在，仅扫 Assets/）
            foreach (string guid in AssetDatabase.FindAssets("t:ScriptableRendererFeature", AssetsSearchFolders))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (string.IsNullOrEmpty(path)) continue;
                var feature = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(path);
                AddRenderFeature(feature, Path.GetFileNameWithoutExtension(path), list);
            }

            // 2) 渲染器数据资产内挂载的 RendererFeature（搜基类 ScriptableRendererData 兼容 URP 7-11 ForwardRendererData / URP 12+ UniversalRendererData / 2D Renderer2DData）
            foreach (string guid in AssetDatabase.FindAssets("t:ScriptableRendererData", AssetsSearchFolders))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (string.IsNullOrEmpty(path)) continue;
                string rendererName = Path.GetFileNameWithoutExtension(path);
                foreach (var obj in AssetDatabase.LoadAllAssetsAtPath(path))
                {
                    if (IsScriptableRendererFeature(obj))
                        AddRenderFeature(obj, rendererName, list);
                }
            }

            // 去重（同名 + 同 renderer + 同激活状态视为同一条）
            return list
                .GroupBy(f => f.name + "\u0001" + f.rendererAsset + "\u0001" + f.active)
                .Select(g => g.First())
                .ToArray();
        }

        private static void AddRenderFeature(
            UnityEngine.Object obj, string rendererAsset, List<RenderFeatureStat> list)
        {
            if (obj == null) return;

            // 反射读取 ScriptableRendererFeature.isActive，避免对 URP 程序集的硬依赖
            bool active = true;
            try
            {
                var prop = obj.GetType().GetProperty(
                    "isActive",
                    BindingFlags.Public | BindingFlags.Instance);
                if (prop != null &&
                    prop.GetMethod != null &&
                    prop.GetIndexParameters().Length == 0)
                {
                    object val = prop.GetValue(obj, null);
                    if (val is bool b)
                        active = b;
                }
            }
            catch (Exception)
            {
                // 忽略异常，保留默认值 active = true
            }

            list.Add(new RenderFeatureStat
            {
                name = obj.GetType().Name,
                active = active,
                rendererAsset = rendererAsset
            });
        }

        /// <summary>按类型名判定对象是否为 ScriptableRendererFeature（避免对 URP 程序集的硬依赖）。</summary>
        private static bool IsScriptableRendererFeature(UnityEngine.Object obj)
        {
            if (obj == null) return false;
            Type t = obj.GetType();
            while (t != null && t != typeof(UnityEngine.Object))
            {
                if (t.FullName ==
                    "UnityEngine.Rendering.Universal.ScriptableRendererFeature")
                    return true;
                t = t.BaseType;
            }
            return false;
        }

        private const long UiScanTimeBudgetMs = 5000L;
        private const long SceneScanTimeBudgetMs = 1500L;
        private const int MaxBinaryFallbackPrefabs = 20;
        // Unity Canvas 组件在 YAML 序列化中的固定 ClassID（223）
        private const string UnityCanvasYamlMarker = "--- !u!223 &";
        private static readonly string[] UiPathHints =
            { "/ui/", "/ui_", "/canvas", "/hud", "/panel", "/window", "/view" };

        /// <summary>
        /// 轻量判定 UI 框架（优先流式 YAML 扫描，避免大项目全量加载 OOM）：
        /// 1) 优先在独立预算（1.5s）内扫描 BuildSettings 中启用的 .unity 场景；
        /// 2) 再优先扫描 Assets/ 下路径含 UI 关键词的 .prefab，剩余 .prefab 在 5s 总预算内流式扫描；
        /// 3) 若工程使用 ForceBinary / 混合序列化导致非 YAML 资产，则有限回退加载最多 20 个优先 UI Prefab 检测；
        /// 4) 未命中 UGUI 时用零开销检查兜底识别 UIToolkit / FairyGUI / NGUI。
        /// </summary>
        private static void ScanPrefabs(ProjectProfile profile)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            bool sawBinaryAsset = EditorSettings.serializationMode == SerializationMode.ForceBinary;

            // 1) 打包启用的场景文件（单独限制在 SceneScanTimeBudgetMs 内，避免大场景耗光总预算）
            foreach (var scene in EditorBuildSettings.scenes)
            {
                if (sw.ElapsedMilliseconds >= SceneScanTimeBudgetMs)
                    break;
                if (scene == null || !scene.enabled || string.IsNullOrEmpty(scene.path))
                    continue;
                if (FileContainsYamlMarker(
                        Path.Combine(ProjectRoot, scene.path),
                        UnityCanvasYamlMarker,
                        sw,
                        SceneScanTimeBudgetMs,
                        out bool isBinary))
                {
                    profile.uiFramework = "UGUI";
                    return;
                }
                if (isBinary)
                    sawBinaryAsset = true;
            }

            // 2) Assets/ 下 prefab：优先扫路径含 UI 关键词的文件，其余在时间预算内扫描
            var uiCandidates = new List<string>();
            var otherCandidates = new List<string>();
            foreach (string guid in AssetDatabase.FindAssets("t:Prefab", AssetsSearchFolders))
            {
                string assetPath = AssetDatabase.GUIDToAssetPath(guid);
                if (string.IsNullOrEmpty(assetPath))
                    continue;
                if (IsLikelyUiPrefabPath(assetPath))
                    uiCandidates.Add(assetPath);
                else
                    otherCandidates.Add(assetPath);
            }

            for (int i = 0; i < uiCandidates.Count; i++)
            {
                if (sw.ElapsedMilliseconds >= UiScanTimeBudgetMs)
                    break;
                if (FileContainsYamlMarker(
                        Path.Combine(ProjectRoot, uiCandidates[i]),
                        UnityCanvasYamlMarker,
                        sw,
                        UiScanTimeBudgetMs,
                        out bool isBinary))
                {
                    profile.uiFramework = "UGUI";
                    return;
                }
                if (isBinary)
                    sawBinaryAsset = true;
            }

            for (int i = 0; i < otherCandidates.Count; i++)
            {
                if (sw.ElapsedMilliseconds >= UiScanTimeBudgetMs)
                    break;
                if (FileContainsYamlMarker(
                        Path.Combine(ProjectRoot, otherCandidates[i]),
                        UnityCanvasYamlMarker,
                        sw,
                        UiScanTimeBudgetMs,
                        out bool isBinary))
                {
                    profile.uiFramework = "UGUI";
                    return;
                }
                if (isBinary)
                    sawBinaryAsset = true;
            }

            // 3) 若存在二进制序列化资产且 YAML 未命中，在剩余预算内有限回退加载少量优先 UI Prefab 检测 Canvas
            if (sawBinaryAsset && sw.ElapsedMilliseconds < UiScanTimeBudgetMs)
            {
                int checkedCount = 0;
                if (TryDetectUguiByLoadingPrefabs(uiCandidates, sw, ref checkedCount) ||
                    TryDetectUguiByLoadingPrefabs(otherCandidates, sw, ref checkedCount))
                {
                    profile.uiFramework = "UGUI";
                    return;
                }
            }

            // 4) 未命中 UGUI 时，用零开销索引/程序集检查识别其他主流 UI 框架
            profile.uiFramework = DetectNonUguiFramework();
        }

        private static bool TryDetectUguiByLoadingPrefabs(
            List<string> candidates,
            System.Diagnostics.Stopwatch sw,
            ref int checkedCount)
        {
            for (int i = 0; i < candidates.Count && checkedCount < MaxBinaryFallbackPrefabs; i++)
            {
                if (sw.ElapsedMilliseconds >= UiScanTimeBudgetMs)
                    return false;
                checkedCount++;
                try
                {
                    var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(candidates[i]);
                    if (prefab != null && prefab.GetComponentInChildren<Canvas>(true) != null)
                        return true;
                }
                catch (Exception)
                {
                    // 忽略损坏或无法加载的 Prefab
                }
            }
            return false;
        }

        private static bool IsLikelyUiPrefabPath(string assetPath)
        {
            string lower = assetPath.Replace('\\', '/').ToLowerInvariant();
            for (int i = 0; i < UiPathHints.Length; i++)
            {
                if (lower.IndexOf(UiPathHints[i], StringComparison.Ordinal) >= 0)
                    return true;
            }
            return false;
        }

        private static bool IsEditorAssetPath(string assetPath)
        {
            if (string.IsNullOrEmpty(assetPath))
                return false;
            string lower = assetPath.Replace('\\', '/').ToLowerInvariant();
            return lower.Contains("/editor/") || lower.StartsWith("editor/", StringComparison.Ordinal);
        }

        private static bool FileContainsYamlMarker(
            string fullPath,
            string marker,
            System.Diagnostics.Stopwatch sw,
            long deadlineMs,
            out bool isBinary)
        {
            isBinary = false;
            try
            {
                if (!File.Exists(fullPath))
                    return false;
                using (var reader = new StreamReader(fullPath, Encoding.UTF8, true))
                {
                    string firstLine = reader.ReadLine();
                    if (firstLine == null)
                        return false;
                    if (!firstLine.StartsWith("%YAML", StringComparison.Ordinal))
                    {
                        isBinary = true;
                        return false;
                    }
                    int lineCount = 1;
                    string line;
                    while ((line = reader.ReadLine()) != null)
                    {
                        if (line.StartsWith(marker, StringComparison.Ordinal))
                            return true;
                        if ((++lineCount & 2047) == 0 && sw.ElapsedMilliseconds >= deadlineMs)
                            return false;
                    }
                }
            }
            catch (Exception)
            {
                // 忽略单个无法读取的文件
            }
            return false;
        }

        private static string DetectNonUguiFramework()
        {
            try
            {
                foreach (string guid in AssetDatabase.FindAssets("t:PanelSettings", AssetsSearchFolders))
                {
                    string path = AssetDatabase.GUIDToAssetPath(guid);
                    if (!IsEditorAssetPath(path))
                        return "UIToolkit";
                }
                foreach (string guid in AssetDatabase.FindAssets("t:VisualTreeAsset", AssetsSearchFolders))
                {
                    string path = AssetDatabase.GUIDToAssetPath(guid);
                    if (!IsEditorAssetPath(path))
                        return "UIToolkit";
                }
            }
            catch (Exception)
            {
                // 低版本 Unity 不含 UIToolkit 类型时忽略
            }

            try
            {
                bool hasUiRoot = false;
                bool hasNguiCompanion = false;
                foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
                {
                    if (asm == null) continue;
                    string name = asm.GetName().Name;
                    if (string.IsNullOrEmpty(name)) continue;
                    if (name.IndexOf("FairyGUI", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        asm.GetType("FairyGUI.Stage", false) != null)
                    {
                        return "FairyGUI";
                    }
                    if (name.Equals("NGUI", StringComparison.OrdinalIgnoreCase))
                    {
                        return "NGUI";
                    }
                    if (!hasUiRoot && asm.GetType("UIRoot", false) != null)
                        hasUiRoot = true;
                    if (!hasNguiCompanion &&
                        (asm.GetType("UIPanel", false) != null || asm.GetType("NGUITools", false) != null))
                    {
                        hasNguiCompanion = true;
                    }
                }
                if (hasUiRoot && hasNguiCompanion)
                    return "NGUI";
            }
            catch (Exception)
            {
                // 忽略程序集枚举异常
            }

            return "Unknown";
        }
    }
}
