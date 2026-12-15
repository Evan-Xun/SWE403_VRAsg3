using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Kitchen.Training.Editor
{
    public static class KitchenTrainingBuild
    {
        [MenuItem("VR Culinary Academy/Build Android Test APK")]
        public static void BuildAndroid()
        {
            const string plaza = "Assets/_Kitchen/Restaurant/Restaurant.unity";
            string[] scenes = EditorBuildSettings.scenes.Where(scene => scene.enabled).Select(scene => scene.path).ToArray();
            if (scenes.Length != 4 || scenes[0] != plaza)
                throw new BuildFailedException("Enable the plaza first, followed by all three training modules in the scene list.");

            string output = Environment.GetEnvironmentVariable("CULINARY_TEST_APK_PATH");
            if (string.IsNullOrWhiteSpace(output))
                output = "TestBuilds/VR-Culinary-Academy-" + PlayerSettings.bundleVersion + "-test.apk";
            output = Path.GetFullPath(output);
            Directory.CreateDirectory(Path.GetDirectoryName(output));
            EditorUserBuildSettings.buildAppBundle = false;
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = output,
                target = BuildTarget.Android,
                options = BuildOptions.None
            });
            if (report.summary.result != BuildResult.Succeeded)
                throw new BuildFailedException($"Android test build {report.summary.result}: {report.summary.totalErrors} errors.");
            Debug.Log($"Android test APK saved to {output} ({report.summary.totalSize:N0} bytes).");
        }
    }
}
