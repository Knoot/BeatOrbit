using System;
using System.IO;
using UnityEditor;
using UnityEngine;

public static class BuildAudioShader
{
    public static void Build()
    {
        const string shaderPath = "Assets/AudioReactive.shader";
        var shader = AssetDatabase.LoadAssetAtPath<Shader>(shaderPath);
        if (shader == null || ShaderUtil.ShaderHasError(shader))
            throw new InvalidOperationException("BeatOrbit audio shader failed to import.");

        var output = Environment.GetEnvironmentVariable("BEATORBIT_SHADER_OUTPUT");
        Directory.CreateDirectory(output);
        var manifest = BuildPipeline.BuildAssetBundles(output, new[]
        {
            new AssetBundleBuild
            {
                assetBundleName = "audio-reactive.bundle",
                assetNames = new[] { shaderPath }
            }
        }, BuildAssetBundleOptions.ChunkBasedCompression | BuildAssetBundleOptions.StrictMode,
            BuildTarget.StandaloneWindows64);
        if (manifest == null)
            throw new InvalidOperationException("BeatOrbit audio shader bundle failed to build.");
    }
}
