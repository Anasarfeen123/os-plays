using System;
using System.IO;
using System.Linq;
using Gridlock.XR;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.XR.Management;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.XR.Management;
using Object = UnityEngine.Object;

namespace Gridlock.Editor
{
    /// <summary>
    /// Browser build: the desktop view of every scene, without the headset and phone AR parts (see WebSceneStripper).
    /// It uses the scenes as they are in Assets/Scenes, so run Build Scenes first after changing a builder.
    /// Menu: GRIDLOCK ▸ Build Web. Batchmode: -executeMethod Gridlock.Editor.GridlockWebSetup.ConfigureAndBuild (-buildTarget WebGL)
    /// </summary>
    public static class GridlockWebSetup
    {
        const string OutputPath = "Builds/Web";

        [MenuItem("GRIDLOCK/Build Web")]
        public static void ConfigureAndBuild()
        {
            Configure();
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.WebGL &&
                !EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.WebGL, BuildTarget.WebGL))
                throw new BuildFailedException("Could not switch to Web. Install Web Build Support for this editor in Unity Hub.");

            Directory.CreateDirectory(OutputPath);
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = EditorBuildSettings.scenes.Where(s => s.enabled && File.Exists(s.path)).Select(s => s.path).ToArray(),
                locationPathName = OutputPath,
                target = BuildTarget.WebGL,
                targetGroup = BuildTargetGroup.WebGL,
                options = BuildOptions.None,
            });
            var summary = report.summary;
            Debug.Log($"[GRIDLOCK] Web build {summary.result}: {OutputPath} ({summary.totalSize / (1024 * 1024)} MB, {summary.totalErrors} errors)");
            if (summary.result != BuildResult.Succeeded) throw new BuildFailedException($"Web build {summary.result}");
        }

        static void Configure()
        {
            var web = NamedBuildTarget.WebGL;
            var version = Environment.GetEnvironmentVariable("OSPLAYS_VERSION");
            if (!string.IsNullOrEmpty(version)) PlayerSettings.bundleVersion = version;
            PlayerSettings.SetManagedStrippingLevel(web, ManagedStrippingLevel.Low);
            PlayerSettings.SetIl2CppCodeGeneration(web, Il2CppCodeGeneration.OptimizeSize);
            PlayerSettings.WebGL.template = "PROJECT:OSPlays";
            PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Gzip;
            PlayerSettings.WebGL.decompressionFallback = true; // GitHub Pages doesn't send the header compressed files need
            PlayerSettings.WebGL.nameFilesAsHashes = true;     // a new release is never mixed with cached files of an old one
            PlayerSettings.WebGL.dataCaching = true;
            PlayerSettings.WebGL.exceptionSupport = WebGLExceptionSupport.ExplicitlyThrownExceptionsOnly;
            PlayerSettings.WebGL.initialMemorySize = 256;
            EditorUserBuildSettings.webGLBuildSubtarget = WebGLTextureSubtarget.DXT;

            // No XR loader in the browser.
            if (EditorBuildSettings.TryGetConfigObject(XRGeneralSettings.k_SettingsKey, out XRGeneralSettingsPerBuildTarget perTarget))
            {
                var xr = perTarget.SettingsForBuildTarget(BuildTargetGroup.WebGL);
                if (xr != null) xr.InitManagerOnStart = false;
            }
            AssetDatabase.SaveAssets();
        }
    }

    /// <summary>
    /// Takes the headset rig, the phone AR rig and the QUIT buttons out of the scenes of a browser build (the scene files
    /// don't change). That keeps the download small, and the VR hand models, which may only ship to Meta devices, out of it.
    /// </summary>
    class WebSceneStripper : IProcessSceneWithReport
    {
        public int callbackOrder => 0;

        public void OnProcessScene(Scene scene, BuildReport report)
        {
            if (report == null || report.summary.platform != BuildTarget.WebGL) return;
            var roots = scene.GetRootGameObjects();

            foreach (var mode in roots.SelectMany(r => r.GetComponentsInChildren<XRModeController>(true)).ToArray())
            {
                var so = new SerializedObject(mode);
                foreach (var name in new[] { "xrOrigin", "arRig" })
                {
                    var rig = so.FindProperty(name);
                    if (rig.objectReferenceValue != null) Object.DestroyImmediate(rig.objectReferenceValue);
                    rig.objectReferenceValue = null;
                }
                so.FindProperty("simulatorPrefab").objectReferenceValue = null;
                so.ApplyModifiedPropertiesWithoutUndo();
            }

            int quits = 0;
            foreach (var button in scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Button>(true)))
                if (button.name == "QUIT") { button.gameObject.SetActive(false); quits++; } // a web page can't close itself
            Debug.Log($"[GRIDLOCK] Web: stripped {scene.name} ({quits} quit buttons hidden)");
        }
    }
}
