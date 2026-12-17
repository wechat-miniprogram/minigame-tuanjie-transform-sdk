package ahp

import org.gradle.api.Plugin
import org.gradle.api.Project

class AhpModulePlugin implements Plugin<Project> {

    @Override
    void apply(Project project) {
        try {
            project.repositories {
                maven { url "${project.rootDir}/localAar" }
            }
        } catch (Exception ignored) {
        }

        project.plugins.withId('com.android.application') {
            project.apply plugin: 'com.tencent.mm.minigame'
            applyAHPCommon(project)
        }

        project.plugins.withId('com.android.library') {
            applyAHPCommon(project)
        }
    }

    private static void applyAHPCommon(Project proj) {
        proj.dependencies {
            compileOnly     "com.tencent.mm.minigame:runtime:${AhpSdkVersion.SDK_VERSION}"
            compileOnly     "com.tencent.mm.minigame:gradle-plugin:${AhpSdkVersion.SDK_VERSION}"
            implementation  "com.tencent.mm.minigame:plugin-sdk:${AhpSdkVersion.SDK_VERSION}"

        }
        proj.android {
            aaptOptions {
                additionalParameters "--package-id", "0x8E", "--allow-reserved-package-id"
            }
        }
    }
}
