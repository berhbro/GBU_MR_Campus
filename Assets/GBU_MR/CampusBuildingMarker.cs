using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class CampusBuildingMarker : MonoBehaviour
{
    public string BuildingId { get; private set; }
    public Collider HitArea { get; private set; }
    private Transform label;
    private TMP_Text labelText;
    private Image labelBackground;
    private Material ownedMaterial;
    private Color normalColor = new Color(0.1f, 0.85f, 1f);

    public void Initialize(CampusBuildingCatalog.Building building, TMP_FontAsset font)
    {
        BuildingId = building.id;
        transform.localScale = Vector3.one * 0.12f;
        HitArea = GetComponent<Collider>();
        var sphere = HitArea as SphereCollider;
        if (sphere) sphere.radius = 0.8f;
        var renderer = GetComponent<Renderer>();
        ownedMaterial = new Material(renderer.sharedMaterial);
        renderer.sharedMaterial = ownedMaterial;
        ownedMaterial.color = normalColor;

        var canvasObject = new GameObject("Label", typeof(RectTransform), typeof(Canvas));
        label = canvasObject.transform;
        label.SetParent(transform, false);
        label.localPosition = new Vector3(0, 1.2f, 0);
        label.localScale = Vector3.one * 0.0125f;
        canvasObject.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
        canvasObject.GetComponent<RectTransform>().sizeDelta = new Vector2(400, 90);
        labelBackground = canvasObject.AddComponent<Image>();
        labelBackground.color = new Color(0.02f, 0.06f, 0.10f, 0.82f);
        labelBackground.raycastTarget = false;
        var textObject = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
        textObject.transform.SetParent(label, false);
        var rect = textObject.GetComponent<RectTransform>();
        rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero; rect.offsetMax = Vector2.zero;
        var text = textObject.GetComponent<TextMeshProUGUI>();
        text.font = font;
        text.text = building.displayName;
        labelText = text;
        text.fontSize = 36;
        text.enableAutoSizing = true;
        text.fontSizeMin = 22;
        text.fontSizeMax = 36;
        text.margin = new Vector4(12, 4, 12, 4);
        text.alignment = TextAlignmentOptions.Center;
        text.color = Color.white;
        text.enableWordWrapping = true;
        text.richText = false;
        text.raycastTarget = false;
    }

    public void SetName(string name) { if (labelText) labelText.text = name; }

    public void SetHovered(bool hovered)
    {
        if (ownedMaterial) ownedMaterial.color = hovered ? Color.yellow : normalColor;
        if (labelBackground) labelBackground.color = hovered ? new Color(0.18f, 0.22f, 0.08f, 0.95f) : new Color(0.02f, 0.06f, 0.10f, 0.82f);
        if (labelText) labelText.color = hovered ? new Color(1f, 0.94f, 0.55f) : Color.white;
    }

    public void FaceCamera(Transform head)
    {
        if (label && head && (label.position - head.position).sqrMagnitude > 0.0001f)
        {
            var delta = label.position - head.position;
            label.rotation = Quaternion.LookRotation(delta, Vector3.up);
            // Bound the scale so distant labels stay legible without dominating nearby ones.
            float factor = Mathf.Clamp(delta.magnitude / 2f, 0.8f, 2f);
            label.localScale = Vector3.one * (0.0125f * factor);
        }
    }

    private void OnDestroy()
    {
        if (ownedMaterial)
        {
            if (Application.isPlaying) Destroy(ownedMaterial);
            else DestroyImmediate(ownedMaterial);
        }
    }
}
