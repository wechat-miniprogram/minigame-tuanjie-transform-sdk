using UnityEditor;
using UnityEditor.Build.Reporting;

namespace WeChatWASM
{
    public class AHPBuilderSettings
    {
        public bool   isDevBuild;
        public bool   stripEngineCode;
        // Also used as the stable prefix for the temporary Android Gradle export directory.
        public string apkFileNameBase = AHPPathUtils.AhpCacheProjectDirectoryPrefix;
        public string apkOutputDir    = "";

        // Use Unity's own types directly — no redundant wrapper enums.
        // architecture and scriptingBackend are NOT stored here;
        // they are read from PlayerSettings at build time and validated in PreCheckPlayerSettings.
        // compressMethod is a user build option (not a PlayerSettings value), so it is stored here.
        public BuildOptions compressMethod = BuildOptions.CompressWithLz4;

        public string appId   = "";

        // Build output type: APK (default, wxapkg plugin) or AAB (bundle, user signs with own keystore).
        public AHPBuildOutput buildOutput = AHPBuildOutput.Wxapkg;

        private static AHPBuilderSettings _inst;
        public static AHPBuilderSettings GetSharedSettings()
        {
            if (_inst == null)
                _inst = new AHPBuilderSettings();
            return _inst;
        }
    }
}
