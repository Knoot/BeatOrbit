using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace BeatOrbit;

internal sealed class AudioLinkDebugPanel : Graphic
{
    private const float Width = 32f;
    private const float Height = 22f;
    private static readonly string[] BandNames = { "Bass", "Low Mid", "High Mid", "Treble" };
    private static readonly Color32[] BandColors =
    {
        new(54, 184, 232, 255), new(48, 204, 148, 255),
        new(170, 140, 246, 255), new(255, 190, 32, 255)
    };
    private static readonly Color32 Track = new(39, 49, 66, 255);
    private Material? _ownedMaterial;

    internal static GameObject? Create(Canvas canvas, int layer)
    {
        var shaderMaterial = AudioReactiveMaterial.CreateDebug();
        if (shaderMaterial == null) return null;

        var panel = new GameObject("BeatOrbit AudioLink Debug", typeof(RectTransform));
        panel.layer = layer;
        var rect = (RectTransform)panel.transform;
        rect.SetParent(canvas.transform, false);
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = new Vector2(55f, 17f);
        rect.sizeDelta = new Vector2(Width, Height);

        var graphic = panel.AddComponent<AudioLinkDebugPanel>();
        graphic._ownedMaterial = shaderMaterial;
        graphic.material = shaderMaterial;
        graphic.raycastTarget = false;
        graphic.Label("BeatOrbit · AudioLink Debug", 0, 9.4f, 29, 1.65f);
        for (var i = 0; i < BandNames.Length; i++)
            graphic.Label(BandNames[i], BandX(i), 0.1f, 7.3f, 1.3f);
        graphic.Label("45 Hz", -12.4f, -9.4f, 6, 1.05f);
        graphic.Label("10 kHz", 12.4f, -9.4f, 6, 1.05f);
        return panel;
    }

    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        Quad(mesh, -16, -11, 16, 11, new Color32(20, 25, 34, 245));
        for (var i = 0; i < BandNames.Length; i++)
        {
            var x = BandX(i);
            Quad(mesh, x - 1.8f, 1.4f, x + 1.8f, 7.9f, Track);
            Quad(mesh, x - 1.8f, 1.4f, x + 1.8f, 7.9f, BandColors[i], 3 + i);
        }

        Quad(mesh, -15.1f, -8.45f, 15.1f, -1.15f, Track);
        const int bars = 48;
        const float spacing = 30f / bars;
        for (var i = 0; i < bars; i++)
        {
            var fraction = (float)i / (bars - 1);
            var x = -15f + i * spacing;
            var tint = Color32.Lerp(BandColors[0], BandColors[3], fraction);
            Quad(mesh, x, -8.35f, x + spacing - 0.08f, -1.25f, tint, 16 + fraction);
        }
    }

    private void Label(string value, float x, float y, float width, float size)
    {
        var item = new GameObject(value, typeof(RectTransform));
        item.layer = gameObject.layer;
        var rect = (RectTransform)item.transform;
        rect.SetParent(transform, false);
        rect.anchoredPosition = new Vector2(x, y);
        rect.sizeDelta = new Vector2(width, 2.2f);
        var label = item.AddComponent<TextMeshProUGUI>();
        label.font = BeatSaberMarkupLanguage.BeatSaberUI.MainTextFont;
        label.text = value;
        label.fontSize = size;
        label.alignment = TextAlignmentOptions.Center;
        label.raycastTarget = false;
        label.color = new Color32(190, 203, 222, 255);
    }

    private static float BandX(int index) => -11.25f + 7.5f * index;

    private static void Quad(VertexHelper mesh, float x0, float y0, float x1, float y1, Color32 tint, float signal = 0)
    {
        var index = mesh.currentVertCount;
        mesh.AddVert(new Vector3(x0, y0, 0), tint, new Vector2(signal, 0));
        mesh.AddVert(new Vector3(x0, y1, 0), tint, new Vector2(signal, 1));
        mesh.AddVert(new Vector3(x1, y1, 0), tint, new Vector2(signal, 1));
        mesh.AddVert(new Vector3(x1, y0, 0), tint, new Vector2(signal, 0));
        mesh.AddTriangle(index, index + 1, index + 2);
        mesh.AddTriangle(index + 2, index + 3, index);
    }

    protected override void OnDestroy()
    {
        if (_ownedMaterial != null) Destroy(_ownedMaterial);
        base.OnDestroy();
    }
}
