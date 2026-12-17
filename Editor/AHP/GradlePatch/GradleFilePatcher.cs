using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace WeChatWASM
{
    internal sealed class GradleFilePatcher
    {
        private readonly GradlePatchContext _ctx;

        internal GradleFilePatcher(GradlePatchContext ctx)
        {
            _ctx = ctx;
        }

        internal void Apply(GradleTargetFile target)
        {
            string filePath = ResolveFilePath(target);
            bool   required = IsRequired(target);

            // Flat 单模块工程（app 模块=根目录、无 launcher/library 子模块）特例路由：
            //   - RootBuildGradle：不 rewrite，只注入 plugins { id 'ahp-module' }，保留业务定义；
            //   - Launcher/Library：这些子模块不存在，直接跳过（文件也不存在，本就会被跳过，
            //     这里显式短路以免任何误判）。
            if (_ctx.IsFlatAppRoot)
            {
                if (target == GradleTargetFile.LauncherBuildGradle
                    || target == GradleTargetFile.LibraryBuildGradle)
                {
                    Debug.Log("[AHP] Flat app-root project: skipping " + target
                        + " patches (no such submodule).");
                    return;
                }
                if (target == GradleTargetFile.RootBuildGradle && File.Exists(filePath))
                {
                    string origRoot = File.ReadAllText(filePath);
                    var flatPatch = new RootFlatInjectAhpModulePluginPatch();
                    string patched = flatPatch.Apply(origRoot, _ctx);
                    string verr = flatPatch.Verify(patched, _ctx);
                    if (verr != null)
                        throw new InvalidOperationException(
                            "[AHP] Patch '" + flatPatch.Name + "' verification failed on RootBuildGradle: " + verr);
                    if (patched != origRoot)
                        File.WriteAllText(filePath, patched);
                    Debug.Log("[AHP] Flat app-root project: injected ahp-module into root build.gradle (no rewrite).");
                    return;
                }
                // 其余 target（GradleProperties / SettingsGradle / GradleWrapperProperties）
                // 走下方通用流程，沿用版本注册表的 patch。
            }

            if (File.Exists(filePath))
            {
                // Only patch modules declaring EXACTLY ONE Android plugin type.
                if (target == GradleTargetFile.LauncherBuildGradle
                    || target == GradleTargetFile.LibraryBuildGradle)
                {
                    string content = File.ReadAllText(filePath);
                    bool hasApp = content.Contains("com.android.application");
                    bool hasLib = content.Contains("com.android.library");
                    if (hasApp == hasLib)
                    {
                        Debug.LogWarning($"[AHP] Skipping patches for {target}: {filePath} — "
                            + (hasApp ? "declares both plugin types." : "no Android plugin declared."));
                        return;
                    }
                    Debug.Log($"[AHP] Guard passed for {target}: "
                        + (hasApp ? "application" : "library") + " module.");
                }

                var patches = GradlePatchRegistry.GetPatches(target, _ctx.Version);
                if (patches.Count > 0)
                {
                    string original = File.ReadAllText(filePath);
                    string content = original;
                    foreach (var patch in patches)
                    {
                        try
                        {
                            content = patch.Apply(content, _ctx);
                        }
                        catch (Exception ex) when (!(ex is NotSupportedException))
                        {
                            throw new InvalidOperationException(
                                $"[AHP] Patch '{patch.Name}' failed on {target}: {ex.Message}", ex);
                        }

                        string verifyError = patch.Verify(content, _ctx);
                        if (verifyError != null)
                        {
                            throw new InvalidOperationException(
                                $"[AHP] Patch '{patch.Name}' verification failed on {target}: {verifyError}");
                        }
                    }
                    // Skip write when nothing changed
                    if (content != original)
                        File.WriteAllText(filePath, content);
                }
            }
            else if (required)
            {
                Debug.LogWarning("[AHP] Required gradle file not found, skipping its patches: " + filePath + "\n"
                    + "If this is `launcher/build.gradle`, the project likely has no top-level launcher module "
                    + "(e.g. a composite/reference project that references a Unity-exported Android). AHP skips the "
                    + "missing module's patches and lets the Gradle build proceed; if the build then fails, point "
                    + "ExportMode=FromExistingAndroidProject at the Unity-exported Application project itself, or use "
                    + "ExportMode=FromUnityProject.");
            }
            else
            {
                Debug.LogWarning("[AHP] " + target + " not found, skipping patches: " + filePath);
            }
        }

        private string ResolveFilePath(GradleTargetFile target)
        {
            switch (target)
            {
                case GradleTargetFile.GradleProperties:        return P("gradle.properties");
                case GradleTargetFile.RootBuildGradle:         return P("build.gradle");
                case GradleTargetFile.LauncherBuildGradle:     return P("launcher", "build.gradle");
                case GradleTargetFile.LibraryBuildGradle:      return P(_ctx.LibraryDirName, "build.gradle");
                case GradleTargetFile.SettingsGradle:          return P("settings.gradle");
                case GradleTargetFile.GradleWrapperProperties: return P("gradle", "wrapper", "gradle-wrapper.properties");
                default: throw new ArgumentOutOfRangeException();
            }
        }

        private static readonly HashSet<GradleTargetFile> _requiredFiles = new HashSet<GradleTargetFile>()
        {
            GradleTargetFile.GradleProperties,
            GradleTargetFile.RootBuildGradle,
            // LauncherBuildGradle / LibraryBuildGradle: not required — composite/reference
            // projects reference them externally via settings.gradle include:/includeBuild:.
            // When they don't exist locally, we skip silently and let Gradle resolve the modules.
            // GradleWrapperProperties: not required — AHP does not modify wrapper properties.
            // SettingsGradle: not required — absent in Unity 2020/2021.
        };

        private bool IsRequired(GradleTargetFile t) => _requiredFiles.Contains(t);

        private string P(params string[] parts)
            => parts.Aggregate(_ctx.ProjectPath, Path.Combine);
    }
}