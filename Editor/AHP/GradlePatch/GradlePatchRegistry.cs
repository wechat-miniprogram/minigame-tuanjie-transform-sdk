using System;
using System.Collections.Generic;
using UnityEngine;

namespace WeChatWASM
{
    internal enum GradleTargetFile
    {
        GradleProperties,
        RootBuildGradle,
        LauncherBuildGradle,
        LibraryBuildGradle,
        SettingsGradle,
        GradleWrapperProperties,
    }

    /// <summary>
    /// 注册条目：该层（AppliesTo 精度）专属的 patch 列表。
    /// </summary>
    internal sealed class PatchRegistration
    {
        public GradleTargetFile            Target    { get; }
        public UnityVersionId              AppliesTo { get; }
        public IReadOnlyList<IGradlePatch> Patches   { get; }

        public PatchRegistration(
            GradleTargetFile   target,
            UnityVersionId     appliesTo,
            params IGradlePatch[] patches)
        {
            Target    = target;
            AppliesTo = appliesTo;
            Patches   = patches;
        }
    }

    // ══════════════════════════════════════════════════════════════════════
    // Patch 工厂 — 每个方法返回一个版本槽的完整 patch 列表。
    //
    // 目录约定：
    //   GradlePatch/<TargetFile>/Shared/      ← Unity 2022.3.61 基线（AGP ~7.x）
    //   GradlePatch/<TargetFile>/<Ver>/       ← 已验证版本的专属实现
    // ══════════════════════════════════════════════════════════════════════

    internal static class GradlePatchFactory
    {
        // ══════════════════════════════════════════════════════════════════
        // 版本专属装配方法
        // ══════════════════════════════════════════════════════════════════

        // ── Unity 2020.3.25f1 — AGP ~4.0.1, 无 plugins {}, unityLibrary ──
        internal static IGradlePatch[] GradleProperties_Unity2020() => new IGradlePatch[]
        {
            new CommentOutAapt2OverridePatch_Unity2020_3_25f1(),      // patch_gradle_properties_0: 注释 aapt2FromMavenOverride
            new AppendOptimizeDependenciesPatch_Unity2020_3_25f1(),   // patch_gradle_properties_1: 追加 optimize-dependencies=false
            new CommentOutEnableR8Patch_Unity2020_3_25f1(),           // patch_gradle_properties_2: 注释 enableR8
        };
        // root build.gradle 不应用 ahp-module：由 launcher/library 各自的
        // LauncherInjectAhpModulePluginPatch / LibraryInjectAhpModulePluginPatch 注入
        // plugins { id 'ahp-module' }。root 用 subprojects { apply plugin: 'ahp-module' }
        // 是错误的——includeBuild 插件无法通过老式 apply plugin: 解析（Plugin not found）。
        // jcenter 已下线，替换为 mavenCentral() 避免无缓存机器构建挂起。
        internal static IGradlePatch[] RootBuildGradle_Unity2020() => new IGradlePatch[]
        {
            new RootReplaceJcenterPatch(),
        };
        internal static IGradlePatch[] LauncherBuildGradle_Unity2020() => new IGradlePatch[]
        {
            new LauncherInjectAhpModulePluginPatch_Unity2020_3_25f1(),   // includeBuild: plugins { id 'ahp-module' }
            new LauncherAddNamespacePatch_Unity2020_3_25f1(),          // patch_launcher_build_1: namespace 注入（no-op：AGP 4.0.x 不支持）
            new LauncherAbiFilterPatch_Unity2020_3_25f1(),             // patch_launcher_build_3: abiFilters → arm64-v8a
            new LauncherCommentDoNotStripPatch_Unity2020_3_25f1(),     // patch_launcher_build_4: 注释非 arm64 doNotStrip
            new LauncherUseLegacyPackagingPatch_Unity2020_3_25f1(),    // patch_launcher_build_5: useLegacyPackaging true→false（safe no-op if absent）
            new LauncherCommentNdkPathPatch_Unity2020_3_25f1(),       // patch_launcher_build_7: 注释 ndkPath（safe no-op：2020 无此行）
        };
        internal static IGradlePatch[] LibraryBuildGradle_Unity2020() => new IGradlePatch[]
        {
            new LibraryInjectAhpModulePluginPatch_Unity2020_3_25f1(),     // includeBuild: plugins { id 'ahp-module' }
            new LibraryAbiFilterPatch_Unity2020_3_25f1(),                  // patch_library_build_1: abiFilters → arm64-v8a
            new LibraryCommentNonArm64Il2CppPatch_Unity2020_3_25f1(),      // patch_library_build_2: 注释非 arm64 BuildIl2Cpp（5 参数签名）
            new LibraryFixIl2CppBuildPatch_Unity2020_3_25f1(),             // patch_library_build_3: 注入 getNdkDir() + il2cpp.exe + 替换 ndkDirectory
        };

        // ── Unity 2021.3.30f1 — AGP ~4.x, 无 plugins {}, unityLibrary ──
        internal static IGradlePatch[] GradleProperties_Unity2021() => new IGradlePatch[]
        {
            new CommentOutAapt2OverridePatch_Unity2021_3_30f1(),      // patch_gradle_properties_0: 注释 aapt2FromMavenOverride
            new AppendOptimizeDependenciesPatch_Unity2021_3_30f1(),   // patch_gradle_properties_1: 追加 optimize-dependencies=false
            new CommentOutEnableR8Patch_Unity2021_3_30f1(),           // patch_gradle_properties_2: 注释 enableR8
        };
        internal static IGradlePatch[] RootBuildGradle_Unity2021() => new IGradlePatch[]
        {
            new RootReplaceJcenterPatch(),
        };
        internal static IGradlePatch[] LauncherBuildGradle_Unity2021() => new IGradlePatch[]
        {
            new LauncherInjectAhpModulePluginPatch_Unity2021_3_30f1(),   // includeBuild: plugins { id 'ahp-module' }
            new LauncherAddNamespacePatch_Unity2021_3_30f1(),          // patch_launcher_build_1: namespace 注入（no-op：AGP 4.x 不支持）
            new LauncherAbiFilterPatch_Unity2021_3_30f1(),             // patch_launcher_build_3: abiFilters → arm64-v8a
            new LauncherCommentDoNotStripPatch_Unity2021_3_30f1(),     // patch_launcher_build_4: 注释非 arm64 doNotStrip
            new LauncherUseLegacyPackagingPatch_Unity2021_3_30f1(),    // patch_launcher_build_5: useLegacyPackaging true→false
            new LauncherCommentNdkPathPatch_Unity2021_3_30f1(),       // patch_launcher_build_7: 注释 ndkPath（safe no-op：2021 无此行）
        };
        internal static IGradlePatch[] LibraryBuildGradle_Unity2021() => new IGradlePatch[]
        {
            new LibraryInjectAhpModulePluginPatch_Unity2021_3_30f1(),     // includeBuild: plugins { id 'ahp-module' }
            new LibraryAbiFilterPatch_Unity2021_3_30f1(),                  // patch_library_build_1: abiFilters → arm64-v8a
            new LibraryCommentNonArm64Il2CppPatch_Unity2021_3_30f1(),      // patch_library_build_2: 注释非 arm64 BuildIl2Cpp（2 参数签名）
            new LibraryFixIl2CppBuildPatch_Unity2021_3_30f1(),             // patch_library_build_3: 注入 getNdkDir() + il2cpp.exe + 替换 ndkDirectory
        };
        // SettingsGradle: 2020/2021 的 settings.gradle 仅含 include，CommentOutBlock 为 no-op。
        internal static IGradlePatch[] SettingsGradle_Unity2020() => new IGradlePatch[]
        {
            new SettingsInjectAhpPluginManagementPatch_Unity2020_3_25f1(),
        };
        internal static IGradlePatch[] SettingsGradle_Unity2021() => new IGradlePatch[]
        {
            new SettingsInjectAhpPluginManagementPatch_Unity2021_3_30f1(),
        };

        // ══════════════════════════════════════════════════════════════════
        // Unity 2022 fallback — 基线 2022.3.61f1
        // AGP ~7.x, plugins {} DSL, settings.gradle (pluginManagement), namespace, useLegacyPackaging。
        // 同时作为新版本适配的默认基线。
        // ══════════════════════════════════════════════════════════════════

        internal static IGradlePatch[] GradleProperties_Unity2022() => new IGradlePatch[]
        {
            new CommentOutAapt2OverridePatch(),      // patch_gradle_properties_0: 注释 aapt2FromMavenOverride
            new AppendOptimizeDependenciesPatch(),   // patch_gradle_properties_1: 追加 optimize-dependencies=false
            new CommentOutEnableR8Patch(),           // patch_gradle_properties_2: 注释 enableR8
        };

        // ── root build.gradle ──────────────────────────────────────────────
        internal static IGradlePatch[] RootBuildGradle_Unity2022() => new IGradlePatch[]
        {
            new RootBuildGradleRewritePatch(),
        };

        // RootBuildGradle_Unity2022_3_62 / GradleWrapperProperties_Unity2022_3_62 已移除。
        // 2022.3.62 走 U(2022) major fallback → 使用 Unity 原生 AGP 7.4.2 + Gradle 7.5.1。
        // 不动 Unity 工具链——Unity 的 android.aapt2FromMavenOverride 已处理 android-35 兼容。

        // ── launcher/build.gradle ──────────────────────────────────────────
        internal static IGradlePatch[] LauncherBuildGradle_Unity2022() => new IGradlePatch[]
        {
            new LauncherInjectAhpModulePluginPatch(),   // includeBuild: plugins { id 'ahp-module' }
            new LauncherAddNamespacePatch(),          // patch_launcher_build_1: namespace 注入（AGP 7.x 有效）
            new LauncherAbiFilterPatch(),             // patch_launcher_build_3: abiFilters → arm64-v8a
            new LauncherCommentDoNotStripPatch(),     // patch_launcher_build_4: 注释非 arm64 doNotStrip
            new LauncherUseLegacyPackagingPatch(),    // patch_launcher_build_5: useLegacyPackaging true→false
            new LauncherCommentNdkPathPatch(),     // patch_launcher_build_7: 注释 ndkPath（Unity 2022+ 有效）
        };

        // ── unityLibrary build.gradle ────────────────────────────────────────
        internal static IGradlePatch[] LibraryBuildGradle_Unity2022() => new IGradlePatch[]
        {
            new LibraryInjectAhpModulePluginPatch(),     // includeBuild: plugins { id 'ahp-module' }
            new LibraryAbiFilterPatch(),                  // patch_library_build_1: abiFilters → arm64-v8a
            new LibraryCommentNonArm64Il2CppPatch(),      // patch_library_build_2: 注释非 arm64 BuildIl2Cpp
            new LibraryFixIl2CppBuildPatch(),             // patch_library_build_3: 注入 getNdkDir() + il2cpp.exe + 替换 ndkDirectory
        };

        // ── settings.gradle ────────────────────────────────────────────────
        internal static IGradlePatch[] SettingsGradle_Unity2022() => new IGradlePatch[]
        {
            new SettingsInjectDrmLocalAarRepoPatch(),       // inject localAar repo inside dependencyResolutionManagement
            new SettingsInjectAhpPluginManagementPatch(),  // includeBuild: pluginManagement { includeBuild 'ahp-build' }
        };

        // ══════════════════════════════════════════════════════════════════
        // Unity 2022.3.62f3 — 仅 GradleProperties 需要特殊处理：
        // 不注释 aapt2FromMavenOverride（Unity 自带的新版 aapt2 能处理 android-35）。
        // 其余 target 走 U(2022) major fallback（Shared 基线）。
        // ══════════════════════════════════════════════════════════════════

        internal static IGradlePatch[] GradleProperties_Unity2022_3_62() => new IGradlePatch[]
        {
            // 注意：不含 CommentOutAapt2OverridePatch — 保留 Unity aapt2 以兼容 android-35
            new AppendOptimizeDependenciesPatch(),
            new CommentOutEnableR8Patch(),
        };

        // ══════════════════════════════════════════════════════════════════
        // Tuanjie 1 fallback — 基线 1.6.10（结构与 Unity 2022 一致）
        // ══════════════════════════════════════════════════════════════════

        internal static IGradlePatch[] GradleProperties_Tuanjie1() => new IGradlePatch[]
        {
            new CommentOutAapt2OverridePatch_Tuanjie1_6_10(),
            new AppendOptimizeDependenciesPatch_Tuanjie1_6_10(),
            new CommentOutEnableR8Patch_Tuanjie1_6_10(),
        };
        internal static IGradlePatch[] RootBuildGradle_Tuanjie1() => new IGradlePatch[]
        {
            new RootBuildGradleRewritePatch_Tuanjie1_6_10(),
        };
        internal static IGradlePatch[] LauncherBuildGradle_Tuanjie1() => new IGradlePatch[]
        {
            new LauncherInjectAhpModulePluginPatch_Tuanjie1_6_10(),   // includeBuild: plugins { id 'ahp-module' }
            new LauncherAddNamespacePatch_Tuanjie1_6_10(),
            new LauncherAbiFilterPatch_Tuanjie1_6_10(),
            new LauncherCommentDoNotStripPatch_Tuanjie1_6_10(),
            new LauncherUseLegacyPackagingPatch_Tuanjie1_6_10(),
            new LauncherCommentNdkPathPatch_Tuanjie1_6_10(),
        };
        internal static IGradlePatch[] LibraryBuildGradle_Tuanjie1() => new IGradlePatch[]
        {
            new LibraryInjectAhpModulePluginPatch_Tuanjie1_6_10(),   // includeBuild: plugins { id 'ahp-module' }
            new LibraryAbiFilterPatch_Tuanjie1_6_10(),
            new LibraryCommentNonArm64Il2CppPatch_Tuanjie1_6_10(),
            new LibraryFixIl2CppBuildPatch_Tuanjie1_6_10(),
        };
        internal static IGradlePatch[] SettingsGradle_Tuanjie1() => new IGradlePatch[]
        {
            new SettingsInjectDrmLocalAarRepoPatch_Tuanjie1_6_10(),  // inject localAar repo inside DRM
            new SettingsInjectAhpPluginManagementPatch_Tuanjie1_6_10(),
        };

        // ══════════════════════════════════════════════════════════════════
        // Tuanjie 1.8.5 — ndkPath 重写 + aapt2 路径自动探测
        // ══════════════════════════════════════════════════════════════════

        internal static IGradlePatch[] GradleProperties_Tuanjie1_8_5() => new IGradlePatch[]
        {
            new RewriteAapt2OverridePatch_Tuanjie1_8_5(),               // rewrite aapt2 path from SDK
            new AppendOptimizeDependenciesPatch_Tuanjie1_6_10(),
            new CommentOutEnableR8Patch_Tuanjie1_6_10(),
        };
        internal static IGradlePatch[] LauncherBuildGradle_Tuanjie1_8_5() => new IGradlePatch[]
        {
            new LauncherInjectAhpModulePluginPatch_Tuanjie1_6_10(),
            new LauncherAddNamespacePatch_Tuanjie1_6_10(),
            new LauncherAbiFilterPatch_Tuanjie1_6_10(),
            new LauncherCommentDoNotStripPatch_Tuanjie1_6_10(),
            new LauncherUseLegacyPackagingPatch_Tuanjie1_6_10(),
            new LauncherRewriteNdkPathPatch_Tuanjie1_8_5(),             // rewrite ndkPath to AHP NDK
        };
        internal static IGradlePatch[] LibraryBuildGradle_Tuanjie1_8_5() => new IGradlePatch[]
        {
            new LibraryInjectAhpModulePluginPatch_Tuanjie1_6_10(),
            new LibraryAbiFilterPatch_Tuanjie1_6_10(),
            new LibraryCommentNonArm64Il2CppPatch_Tuanjie1_6_10(),
            new LibraryFixIl2CppBuildPatch_Tuanjie1_8_5(),              // rewrite ndkPath + getNdkDir
        };
    }

    // ══════════════════════════════════════════════════════════════════════
    // 版本注册表 — highest-specificity-wins (patch=3 > minor=2 > major=1)
    // ══════════════════════════════════════════════════════════════════════

    internal static class UnityPatchRegistry
    {
        // U(maj) / U(maj,min) / U(maj,min,patch)
        private static UnityVersionId U(int maj)                     => new UnityVersionId("unity", maj);
        private static UnityVersionId U(int maj, int min)            => new UnityVersionId("unity", maj, min);
        private static UnityVersionId U(int maj, int min, int patch) => new UnityVersionId("unity", maj, min, patch);

        // T(maj) / T(maj,min) / T(maj,min,patch) — Tuanjie 引擎
        private static UnityVersionId T(int maj)                     => new UnityVersionId("tuanjie", maj);
        private static UnityVersionId T(int maj, int min)            => new UnityVersionId("tuanjie", maj, min);
        private static UnityVersionId T(int maj, int min, int patch) => new UnityVersionId("tuanjie", maj, min, patch);

        internal static readonly List<PatchRegistration> All = new List<PatchRegistration>()
        {
            // ════════════════════════════════════════════════════════
            // Unity 2020 — 基线 2020.3.25f1
            // ════════════════════════════════════════════════════════
            new PatchRegistration(GradleTargetFile.GradleProperties,    U(2020, 3, 25), GradlePatchFactory.GradleProperties_Unity2020()),
            new PatchRegistration(GradleTargetFile.GradleProperties,    U(2020),        GradlePatchFactory.GradleProperties_Unity2020()),

            new PatchRegistration(GradleTargetFile.RootBuildGradle,     U(2020, 3, 25), GradlePatchFactory.RootBuildGradle_Unity2020()),
            new PatchRegistration(GradleTargetFile.RootBuildGradle,     U(2020),        GradlePatchFactory.RootBuildGradle_Unity2020()),

            new PatchRegistration(GradleTargetFile.LauncherBuildGradle, U(2020, 3, 25), GradlePatchFactory.LauncherBuildGradle_Unity2020()),
            new PatchRegistration(GradleTargetFile.LauncherBuildGradle, U(2020),        GradlePatchFactory.LauncherBuildGradle_Unity2020()),

            new PatchRegistration(GradleTargetFile.LibraryBuildGradle,  U(2020, 3, 25), GradlePatchFactory.LibraryBuildGradle_Unity2020()),
            new PatchRegistration(GradleTargetFile.LibraryBuildGradle,  U(2020),        GradlePatchFactory.LibraryBuildGradle_Unity2020()),

            new PatchRegistration(GradleTargetFile.SettingsGradle,      U(2020, 3, 25), GradlePatchFactory.SettingsGradle_Unity2020()),
            new PatchRegistration(GradleTargetFile.SettingsGradle,      U(2020),        GradlePatchFactory.SettingsGradle_Unity2020()),

            // GradleWrapperProperties: Unity 2020 不需修改 wrapper
            new PatchRegistration(GradleTargetFile.GradleWrapperProperties, U(2020),    new IGradlePatch[0]),

            // ════════════════════════════════════════════════════════
            // Unity 2021 — 基线 2021.3.30f1
            // ════════════════════════════════════════════════════════
            new PatchRegistration(GradleTargetFile.GradleProperties,    U(2021, 3, 30), GradlePatchFactory.GradleProperties_Unity2021()),
            new PatchRegistration(GradleTargetFile.GradleProperties,    U(2021),        GradlePatchFactory.GradleProperties_Unity2021()),

            new PatchRegistration(GradleTargetFile.RootBuildGradle,     U(2021, 3, 30), GradlePatchFactory.RootBuildGradle_Unity2021()),
            new PatchRegistration(GradleTargetFile.RootBuildGradle,     U(2021),        GradlePatchFactory.RootBuildGradle_Unity2021()),

            new PatchRegistration(GradleTargetFile.LauncherBuildGradle, U(2021, 3, 30), GradlePatchFactory.LauncherBuildGradle_Unity2021()),
            new PatchRegistration(GradleTargetFile.LauncherBuildGradle, U(2021),        GradlePatchFactory.LauncherBuildGradle_Unity2021()),

            new PatchRegistration(GradleTargetFile.LibraryBuildGradle,  U(2021, 3, 30), GradlePatchFactory.LibraryBuildGradle_Unity2021()),
            new PatchRegistration(GradleTargetFile.LibraryBuildGradle,  U(2021),        GradlePatchFactory.LibraryBuildGradle_Unity2021()),

            new PatchRegistration(GradleTargetFile.SettingsGradle,      U(2021, 3, 30), GradlePatchFactory.SettingsGradle_Unity2021()),
            new PatchRegistration(GradleTargetFile.SettingsGradle,      U(2021),        GradlePatchFactory.SettingsGradle_Unity2021()),

            // GradleWrapperProperties: Unity 2021 不需修改 wrapper
            new PatchRegistration(GradleTargetFile.GradleWrapperProperties, U(2021),    new IGradlePatch[0]),

            // ════════════════════════════════════════════════════════
            // Unity 2022 — 基线 2022.3.61f1 (AGP ~7.x, plugins {} DSL)
            // ════════════════════════════════════════════════════════
            new PatchRegistration(GradleTargetFile.GradleProperties,    U(2022, 3, 61), GradlePatchFactory.GradleProperties_Unity2022()),
            new PatchRegistration(GradleTargetFile.GradleProperties,    U(2022),        GradlePatchFactory.GradleProperties_Unity2022()),

            new PatchRegistration(GradleTargetFile.RootBuildGradle,     U(2022, 3, 61), GradlePatchFactory.RootBuildGradle_Unity2022()),
            new PatchRegistration(GradleTargetFile.RootBuildGradle,     U(2022),        GradlePatchFactory.RootBuildGradle_Unity2022()),

            new PatchRegistration(GradleTargetFile.LauncherBuildGradle, U(2022, 3, 61), GradlePatchFactory.LauncherBuildGradle_Unity2022()),
            new PatchRegistration(GradleTargetFile.LauncherBuildGradle, U(2022),        GradlePatchFactory.LauncherBuildGradle_Unity2022()),

            new PatchRegistration(GradleTargetFile.LibraryBuildGradle,  U(2022, 3, 61), GradlePatchFactory.LibraryBuildGradle_Unity2022()),
            new PatchRegistration(GradleTargetFile.LibraryBuildGradle,  U(2022),        GradlePatchFactory.LibraryBuildGradle_Unity2022()),

            new PatchRegistration(GradleTargetFile.SettingsGradle,      U(2022, 3, 61), GradlePatchFactory.SettingsGradle_Unity2022()),
            new PatchRegistration(GradleTargetFile.SettingsGradle,      U(2022),        GradlePatchFactory.SettingsGradle_Unity2022()),

            // GradleWrapperProperties: Shared 基线不需修改 wrapper
            new PatchRegistration(GradleTargetFile.GradleWrapperProperties, U(2022),    new IGradlePatch[0]),

            // ════════════════════════════════════════════════════════
            // Unity 2022.3.62f3 — 仅 GradleProperties 需 patch-level 覆盖：
            // 保留 aapt2FromMavenOverride（Unity 自带 aapt2 能处理 android-35）。
            // 其余 target（AGP/Gradle/JDK）走 U(2022) major fallback：
            //   不改 Unity 原生 AGP 7.4.2、Gradle wrapper 7.5.1、JDK 11。
            //   Unity 工具链经官方验证 + 大量工程验证，AHP 不得强制修改。
            // ════════════════════════════════════════════════════════
            new PatchRegistration(GradleTargetFile.GradleProperties, U(2022, 3, 62), GradlePatchFactory.GradleProperties_Unity2022_3_62()),

            // ════════════════════════════════════════════════════════
            // 2023.x — 无已验证基线版本，不注册。
            // 命中时 GetPatches 抛 NotSupportedException，提示需要先验证再添加注册行。
            // ════════════════════════════════════════════════════════

            // ════════════════════════════════════════════════════════
            // Tuanjie 1 — 基线 1.6.10
            // ════════════════════════════════════════════════════════
            new PatchRegistration(GradleTargetFile.GradleProperties,    T(1, 6, 10),    GradlePatchFactory.GradleProperties_Tuanjie1()),
            new PatchRegistration(GradleTargetFile.GradleProperties,    T(1, 8, 5),     GradlePatchFactory.GradleProperties_Tuanjie1_8_5()),
            new PatchRegistration(GradleTargetFile.GradleProperties,    T(1),           GradlePatchFactory.GradleProperties_Tuanjie1()),

            new PatchRegistration(GradleTargetFile.RootBuildGradle,     T(1, 6, 10),    GradlePatchFactory.RootBuildGradle_Tuanjie1()),
            new PatchRegistration(GradleTargetFile.RootBuildGradle,     T(1, 8, 5),     GradlePatchFactory.RootBuildGradle_Tuanjie1()),
            new PatchRegistration(GradleTargetFile.RootBuildGradle,     T(1),           GradlePatchFactory.RootBuildGradle_Tuanjie1()),

            new PatchRegistration(GradleTargetFile.LauncherBuildGradle, T(1, 6, 10),    GradlePatchFactory.LauncherBuildGradle_Tuanjie1()),
            new PatchRegistration(GradleTargetFile.LauncherBuildGradle, T(1, 8, 5),     GradlePatchFactory.LauncherBuildGradle_Tuanjie1_8_5()),
            new PatchRegistration(GradleTargetFile.LauncherBuildGradle, T(1),           GradlePatchFactory.LauncherBuildGradle_Tuanjie1()),

            new PatchRegistration(GradleTargetFile.LibraryBuildGradle,  T(1, 6, 10),    GradlePatchFactory.LibraryBuildGradle_Tuanjie1()),
            new PatchRegistration(GradleTargetFile.LibraryBuildGradle,  T(1, 8, 5),     GradlePatchFactory.LibraryBuildGradle_Tuanjie1_8_5()),
            new PatchRegistration(GradleTargetFile.LibraryBuildGradle,  T(1),           GradlePatchFactory.LibraryBuildGradle_Tuanjie1()),

            new PatchRegistration(GradleTargetFile.SettingsGradle,      T(1, 6, 10),    GradlePatchFactory.SettingsGradle_Tuanjie1()),
            new PatchRegistration(GradleTargetFile.SettingsGradle,      T(1, 8, 5),     GradlePatchFactory.SettingsGradle_Tuanjie1()),
            new PatchRegistration(GradleTargetFile.SettingsGradle,      T(1),           GradlePatchFactory.SettingsGradle_Tuanjie1()),

            // GradleWrapperProperties: Tuanjie 1.x 不需修改 wrapper
            new PatchRegistration(GradleTargetFile.GradleWrapperProperties, T(1),       new IGradlePatch[0]),

            // ════════════════════════════════════════════════════════
            // Tuanjie 2022.3.x — 复用 Unity 2022 patcher
            // ════════════════════════════════════════════════════════
            new PatchRegistration(GradleTargetFile.GradleProperties,    T(2022, 3, 62), GradlePatchFactory.GradleProperties_Unity2022_3_62()),  // 保留 aapt2 (android-35)
            new PatchRegistration(GradleTargetFile.GradleProperties,    T(2022),        GradlePatchFactory.GradleProperties_Unity2022()),
            new PatchRegistration(GradleTargetFile.RootBuildGradle,     T(2022),        GradlePatchFactory.RootBuildGradle_Unity2022()),
            new PatchRegistration(GradleTargetFile.LauncherBuildGradle, T(2022),        GradlePatchFactory.LauncherBuildGradle_Unity2022()),
            new PatchRegistration(GradleTargetFile.LibraryBuildGradle,  T(2022),        GradlePatchFactory.LibraryBuildGradle_Unity2022()),
            new PatchRegistration(GradleTargetFile.SettingsGradle,      T(2022),        GradlePatchFactory.SettingsGradle_Unity2022()),

            // GradleWrapperProperties: Tuanjie 2022.3.x 不需修改 wrapper
            new PatchRegistration(GradleTargetFile.GradleWrapperProperties, T(2022),    new IGradlePatch[0]),
        };
    }

    // ══════════════════════════════════════════════════════════════════════
    // 统一查询入口 — highest-specificity-wins
    // ══════════════════════════════════════════════════════════════════════

    internal static class GradlePatchRegistry
    {
        /// <summary>
        /// 返回指定版本 + 目标文件的 patch 列表。最高精度层优先，粗粒度层不叠加。
        /// 版本未注册时 throw NotSupportedException。
        /// </summary>
        internal static IReadOnlyList<IGradlePatch> GetPatches(
            GradleTargetFile target, UnityVersionId version)
        {
            var source = UnityPatchRegistry.All;

            // 按 Specificity 分层收集（1=major, 2=minor, 3=patch）
            var layers = new List<IGradlePatch>[4];
            for (int i = 0; i < 4; i++) layers[i] = new List<IGradlePatch>();

            bool anyMatch = false;
            foreach (var reg in source)
            {
                if (reg.Target != target) continue;
                if (!reg.AppliesTo.IsPrefixOf(version)) continue;
                anyMatch = true;
                layers[reg.AppliesTo.Specificity].AddRange(reg.Patches);
            }

            // 未命中任何注册条目 → 该版本尚未适配，拒绝执行
            if (!anyMatch)
                throw new NotSupportedException(
                    $"[AHP] Version '{version}' is not supported for {target}. " +
                    $"Add a versioned entry to UnityPatchRegistry.");

            // 最高精度优先：从 patch(3) → minor(2) → major(1) 找第一个非空层
            for (int i = 3; i >= 1; i--)
            {
                if (layers[i].Count == 0) continue;

                // major fallback 命中（patch 层为空）→ 复用同大版本已验证基线 patcher
                if (i < 3)
                    Debug.Log(
                        $"[AHP] Version '{version}' using fallback (specificity={i}) for {target} " +
                        $"(same patcher as verified baseline).");

                return layers[i];
            }

            // anyMatch=true 但所有具体层均为空 → 版本已注册，该目标文件无 patch
            return Array.Empty<IGradlePatch>();
        }
    }
}
