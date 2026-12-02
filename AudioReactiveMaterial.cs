using System;
using System.IO;
using IPA.Loader;
using UnityEngine;

namespace BeatOrbit;

internal static class AudioReactiveMaterial
{
    private const string ResourceName = "BeatOrbit.AudioReactive.bundle";
    private static Shader? _shader;
    private static bool _loadAttempted;

    internal static bool IsAvailable =>
        PluginManager.GetPluginFromId("AudioLink")?.Assembly != null &&
        typeof(AudioReactiveMaterial).Assembly.GetManifestResourceInfo(ResourceName) != null;

    internal static Material? Create()
    {
        var intensity = Mathf.Clamp(Plugin.Settings.AudioIntensity, 0, 200);
        if (!Plugin.Settings.InGameSettingsEnabled && (!Plugin.Settings.AudioReactiveGraph || intensity == 0)) return null;
        var material = CreateDebug();
        if (material != null) ApplySettings(material);
        return material;
    }

    internal static void ApplySettings(Material material)
    {
        var intensity = Plugin.Settings.AudioReactiveGraph ? Mathf.Clamp(Plugin.Settings.AudioIntensity, 0, 200) : 0;
        material.SetFloat("_AudioIntensity", intensity / 100f);
    }

    internal static Material? CreateDebug()
    {
        if (!IsAvailable) return null;
        if (!_loadAttempted)
        {
            _loadAttempted = true;
            try
            {
                using var resource = typeof(AudioReactiveMaterial).Assembly.GetManifestResourceStream(ResourceName)!;
                using var bytes = new MemoryStream();
                resource.CopyTo(bytes);
                var bundle = AssetBundle.LoadFromMemory(bytes.ToArray());
                if (bundle != null)
                {
                    try { _shader = bundle.LoadAsset<Shader>("assets/audioreactive.shader"); }
                    finally { bundle.Unload(false); }
                }

                if (_shader == null || !_shader.isSupported)
                    Plugin.Log.Warn("BeatOrbit audio shader is unavailable on this build.");
            }
            catch (Exception error)
            {
                Plugin.Log.Warn($"BeatOrbit audio shader could not load: {error.Message}");
            }
        }

        return _shader != null && _shader.isSupported ? new Material(_shader) : null;
    }
}
