namespace WeChatWASM
{
    // Unity 2022.3.61f1 fallback (Unity/Tuanjie 分家前最后一个 LTS). AGP 7.x, plugins {} block, namespace DSL.
    internal sealed class LauncherAppendWxminigameBlockPatch : IGradlePatch
    {
        public string Name => "LauncherAppendWxminigameBlock";

        private const string Marker = "wxminigame {";

        private const string AppendContent = @"
wxminigame {
    transform {
        whiteList += ""surfaceview""
        whiteList += ""isolated""
    }
    packagePlugin {
        pluginTypes {
            def outputDir = ""${rootProject.relativePath(project.buildDir)}/outputs/apk/plugin""
            debug {
                buildTask = ""${project.path}:assemblePluginDebug""
                apkPath = ""$outputDir/${project.name}-plugin-debug.apk""
            }
            release {
                buildTask = ""${project.path}:assemblePluginRelease""
                apkPath = ""$outputDir/${project.name}-plugin-release.apk""
            }
        }
        businessName = 'WVAPlugin'
        version = 1
        uuidNickName = ""1.0""
    }
}
";

        public string Apply(string content, GradlePatchContext ctx)
        {
            if (content.Contains(Marker))
                return content;

            return content.TrimEnd('\n', '\r') + "\n" + AppendContent;
        }

        public string Verify(string content, GradlePatchContext ctx)
        {
            return content.Contains(Marker)
                ? null
                : $"Expected '{Marker}' not found after patch.";
        }
    }
}
