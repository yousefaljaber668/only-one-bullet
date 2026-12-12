using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// Activated only by Build.ps1 -GraphicsSmoke. No gameplay scene is modified.
public sealed class GraphicsSmokeProbe : MonoBehaviour
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
#if JAM_GRAPHICS_SMOKE
        Debug.Log("JAM_GRAPHICS_SMOKE_START");
        new GameObject("Graphics smoke probe").AddComponent<GraphicsSmokeProbe>();
#endif
    }

    IEnumerator Start()
    {
        yield return new WaitForSecondsRealtime(2);
        var camera = Camera.main;
        if (camera == null) { Debug.LogError("JAM_GRAPHICS_SMOKE_FAIL no camera"); yield break; }
        var cameraData = camera.GetUniversalAdditionalCameraData();
        bool originalPost = cameraData.renderPostProcessing;
        var existing = FindObjectsByType<Volume>(FindObjectsSortMode.None);
        var enabled = new bool[existing.Length];
        for (int i = 0; i < existing.Length; i++) { enabled[i] = existing[i].enabled; existing[i].enabled = false; }
        var volume = gameObject.AddComponent<Volume>();
        volume.isGlobal = true;
        volume.priority = 10000;
        var profile = ScriptableObject.CreateInstance<VolumeProfile>();
        volume.sharedProfile = profile;
        var bloom = profile.Add<Bloom>(true);
        bloom.intensity.Override(2f); bloom.threshold.Override(0.1f);
        var vignette = profile.Add<Vignette>(true);
        vignette.intensity.Override(0.7f); vignette.smoothness.Override(0.8f);
        var tone = profile.Add<Tonemapping>(true);
        tone.mode.Override(TonemappingMode.ACES);
        var grading = profile.Add<ColorAdjustments>(true);
        grading.saturation.Override(-100f); grading.postExposure.Override(-1f);
        VolumeComponent[] effects = { bloom, vignette, tone, grading };
        string[] names = { "bloom", "vignette", "tonemapping", "grading" };
        foreach (var effect in effects) effect.active = false;
        cameraData.renderPostProcessing = true;
        bool passed = true;
        string measurements = "";
        Color[] baseline = null;
        try
        {
            for (int frame = 0; frame < 4; frame++) yield return new WaitForEndOfFrame();
            baseline = Capture();
            for (int i = 0; i < effects.Length; i++)
            {
                effects[i].active = true;
                for (int frame = 0; frame < 4; frame++) yield return new WaitForEndOfFrame();
                var pixels = Capture();
                double difference = 0;
                for (int p = 0; p < pixels.Length; p++)
                    difference += Math.Abs(pixels[p].r - baseline[p].r) + Math.Abs(pixels[p].g - baseline[p].g) + Math.Abs(pixels[p].b - baseline[p].b);
                difference /= pixels.Length * 3;
                measurements += " " + names[i] + "=" + difference.ToString("F6", System.Globalization.CultureInfo.InvariantCulture);
                passed &= difference > 0.002;
                effects[i].active = false;
            }
            if (passed) Debug.Log("JAM_GRAPHICS_SMOKE_PASS" + measurements);
            else Debug.LogError("JAM_GRAPHICS_SMOKE_FAIL" + measurements);
        }
        finally
        {
            cameraData.renderPostProcessing = originalPost;
            for (int i = 0; i < existing.Length; i++) if (existing[i]) existing[i].enabled = enabled[i];
            Destroy(profile);
            Destroy(gameObject);
        }
    }

    static Color[] Capture()
    {
        var texture = new Texture2D(Screen.width, Screen.height, TextureFormat.RGB24, false);
        texture.ReadPixels(new Rect(0, 0, Screen.width, Screen.height), 0, 0, false);
        texture.Apply(false);
        var samples = new Color[64 * 48];
        for (int y = 0; y < 48; y++)
            for (int x = 0; x < 64; x++)
                samples[y * 64 + x] = texture.GetPixel((x * texture.width + texture.width / 2) / 64, (y * texture.height + texture.height / 2) / 48);
        Destroy(texture);
        return samples;
    }
}
