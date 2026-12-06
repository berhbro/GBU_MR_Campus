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
    private Transform billboard;
    private Transform floatingDiamond;
    private SpriteRenderer diamondRenderer;
    private Sprite normalSprite, hoverSprite;
    private const float FloatAmplitude = 0.003f;
    private const float FloatPeriod = 2f;

    public void Initialize(CampusBuildingCatalog.Building building, TMP_FontAsset font,
        Sprite normal, Sprite hovered, Sprite stem)
    {
        BuildingId = building.id;
        // Keep the saved point and ray target stationary; animate only the visible artwork.
        transform.localScale = Vector3.one;
        var sphere = gameObject.AddComponent<SphereCollider>();
        sphere.radius = 0.05f;
        HitArea = sphere;
        normalSprite = normal;
        hoverSprite = hovered ? hovered : normal;

        billboard = new GameObject("Marker Billboard").transform;
        billboard.SetParent(transform, false);
        if (stem) CreateSprite("Guide Stem", stem);
        diamondRenderer = CreateSprite("Floating Diamond", normalSprite);
        floatingDiamond = diamondRenderer.transform;

        var canvasObject = new GameObject("Label", typeof(RectTransform), typeof(Canvas));
        label = canvasObject.transform;
        label.SetParent(billboard, false);
        label.localPosition = new Vector3(0, 0.055f, 0);
        label.localScale = Vector3.one * 0.0005f;
        canvasObject.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
        canvasObject.GetComponent<RectTransform>().sizeDelta = new Vector2(360, 70);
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

    private SpriteRenderer CreateSprite(string objectName, Sprite sprite)
    {
        var visual = new GameObject(objectName);
        visual.transform.SetParent(billboard, false);
        var spriteRenderer = visual.AddComponent<SpriteRenderer>();
        spriteRenderer.sprite = sprite;
        return spriteRenderer;
    }

    private void Update()
    {
        if (floatingDiamond)
            floatingDiamond.localPosition = Vector3.up *
                (FloatAmplitude * Mathf.Sin(Time.time * (2f * Mathf.PI / FloatPeriod)));
    }

    public void SetName(string name) { if (labelText) labelText.text = name; }

    public void SetHovered(bool hovered)
    {
        if (diamondRenderer) diamondRenderer.sprite = hovered ? hoverSprite : normalSprite;
        if (labelBackground) labelBackground.color = hovered ? new Color(0.18f, 0.22f, 0.08f, 0.95f) : new Color(0.02f, 0.06f, 0.10f, 0.82f);
        if (labelText) labelText.color = hovered ? new Color(1f, 0.94f, 0.55f) : Color.white;
    }

    public void FaceCamera(Transform head)
    {
        if (billboard && label && head && (billboard.position - head.position).sqrMagnitude > 0.0001f)
        {
            var delta = billboard.position - head.position;
            billboard.rotation = Quaternion.LookRotation(delta, Vector3.up);
            // Bound the scale so distant labels stay legible without dominating nearby ones.
            float factor = Mathf.Clamp(delta.magnitude / 2f, 0.9f, 1.5f);
            label.localScale = Vector3.one * (0.0005f * factor);
        }
    }
}
