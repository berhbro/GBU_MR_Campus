using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// World-space UI driven by the existing controller rays, without another XR input module.
public sealed class BuildingManagementPanel : MonoBehaviour
{
    public sealed class Item
    {
        public string id, name, description;
        public bool hasPosition, canMove, canEdit, canDelete;
    }

    public Action OpenRequested, CloseRequested, AddRequested, CancelInputRequested;
    public Action<string> MoveRequested, RenameRequested, DescriptionRequested, DeleteRequested;
    public Func<List<Item>> GetItems;
    public Func<bool> CanAdd;
    public bool IsOpen => window && window.gameObject.activeSelf;

    private enum View { List, Edit, Delete }
    private View view;
    private string selection, message = "";
    private int page;
    private const int PageSize = 6;
    private Transform canvas;
    private GameObject instructionsSurface;
    private TMP_FontAsset font;
    private RectTransform entry, cancelInput, window;
    private readonly List<Target> targets = new List<Target>();
    private readonly LineRenderer[] rays = new LineRenderer[2];
    private Material rayMaterial;
    private bool enabledForStaff, actionTaken;
    private sealed class Target
    {
        public RectTransform rect;
        public Button button;
        public Image image;
        public Color color;
        public bool hovered;
    }

    public void Initialize(TMP_Text instructions, Material laserMaterial)
    {
        canvas = instructions.GetComponentInParent<Canvas>().transform;
        instructionsSurface = instructions.transform.parent.gameObject;
        font = instructions.font;
        rayMaterial = laserMaterial;
        float edge = ((RectTransform)canvas).rect.width * 0.5f;
        entry = MakeButton(canvas, "建筑管理入口", "建筑管理", edge + 115, 60, 190, 76,
            () => OpenRequested?.Invoke(), new Color(0.03f, 0.35f, 0.46f));
        entry.gameObject.SetActive(false);
        cancelInput = MakeButton(canvas, "取消输入", "取消输入", edge + 115, 60, 190, 76,
            () => CancelInputRequested?.Invoke(), new Color(0.45f, 0.10f, 0.14f));
        cancelInput.gameObject.SetActive(false);
    }

    public void SetStaffVisible(bool visible, bool moving)
    {
        enabledForStaff = visible;
        if (entry) entry.gameObject.SetActive(visible && !IsOpen && !cancelInput.gameObject.activeSelf);
        if (entry) entry.GetComponentInChildren<TMP_Text>().text = moving ? "取消移动 / 返回" : "建筑管理";
        if (!visible)
        {
            if (window) window.gameObject.SetActive(false);
            if (cancelInput) cancelInput.gameObject.SetActive(false);
            if (instructionsSurface) instructionsSurface.SetActive(true);
            HidePointers();
        }
    }

    public void Open()
    {
        view = View.List;
        selection = null;
        message = "";
        Resume();
    }

    public void Resume(string notification = "")
    {
        message = notification;
        Build();
        entry.gameObject.SetActive(false);
        cancelInput.gameObject.SetActive(false);
        instructionsSurface.SetActive(false);
    }

    public void Suspend()
    {
        if (window) window.gameObject.SetActive(false);
        instructionsSurface.SetActive(true);
        entry.gameObject.SetActive(false);
        cancelInput.gameObject.SetActive(false);
        HidePointers();
    }

    public void ShowInputCancel()
    {
        Suspend();
        cancelInput.gameObject.SetActive(true);
    }

    public void Close()
    {
        Suspend();
        entry.gameObject.SetActive(enabledForStaff);
    }

    public void ShowList(string notification = "")
    {
        view = View.List;
        selection = null;
        Resume(notification);
    }

    private void Build()
    {
        if (window)
        {
            window.gameObject.SetActive(false);
            DestroyUiObject(window.gameObject);
        }
        targets.RemoveAll(t => t.rect != entry && t.rect != cancelInput);
        window = MakeRect(canvas, "建筑管理面板", 0, 0, 900, 650);
        window.localPosition += Vector3.back * 25f;
        var background = window.gameObject.AddComponent<Image>();
        background.color = new Color(0.025f, 0.055f, 0.09f, 0.98f);
        background.raycastTarget = false;
        MakeText(window, "标题", "建筑图标管理", -180, 280, 480, 52, 34);
        MakeButton(window, "关闭", "×", 400, 280, 62, 62, () => CloseRequested?.Invoke(), new Color(0.45f, 0.10f, 0.14f));

        var items = GetItems != null ? GetItems() : new List<Item>();
        var selected = items.Find(i => i.id == selection);
        if (view != View.List && selected == null) { view = View.List; selection = null; }
        if (view == View.List) BuildList(items);
        else if (view == View.Edit) BuildEdit(selected);
        else BuildDelete(selected);
    }

    private void BuildList(List<Item> items)
    {
        int pages = Mathf.Max(1, (items.Count + PageSize - 1) / PageSize);
        page = Mathf.Clamp(page, 0, pages - 1);
        MakeText(window, "列表表头", "建筑名称 / 状态", -240, 215, 340, 40, 23);
        MakeText(window, "操作表头", "操作", 220, 215, 350, 40, 23);
        for (int index = page * PageSize; index < Mathf.Min(items.Count, (page + 1) * PageSize); index++)
        {
            Item item = items[index];
            float y = 151 - (index % PageSize) * 61;
            var row = MakeRect(window, "建筑行_" + item.id, 0, y, 844, 54);
            var image = row.gameObject.AddComponent<Image>();
            image.color = new Color(0.08f, 0.13f, 0.19f, 1f);
            image.raycastTarget = false;
            MakeText(row, "名称", item.name + (item.hasPosition ? "" : "（未标定）"), -231, 0, 350, 48, 24);
            MakeButton(row, "移动", "移动", 38, 0, 108, 44, () => MoveRequested?.Invoke(item.id), null, item.canMove);
            MakeButton(row, "编辑", "编辑", 170, 0, 108, 44, () => { selection = item.id; view = View.Edit; Resume(); }, null, item.canEdit);
            MakeButton(row, "删除", "删除", 302, 0, 108, 44, () => { selection = item.id; view = View.Delete; Resume(); }, new Color(0.40f, 0.10f, 0.14f), item.canDelete);
        }
        MakeText(window, "状态", string.IsNullOrEmpty(message) ? "用任一手柄射线指向按钮，按扳机操作" : message, 0, -224, 820, 64, 23);
        MakeButton(window, "上一页", "上一页", -340, -284, 132, 48, () => { page--; Resume(); }, null, page > 0);
        MakeText(window, "页码", (page + 1) + " / " + pages + " 页 · " + items.Count + " 栋", -145, -284, 240, 44, 22);
        MakeButton(window, "下一页", "下一页", 45, -284, 132, 48, () => { page++; Resume(); }, null, page < pages - 1);
        MakeButton(window, "新增建筑", "+ 新增建筑", 295, -284, 220, 48, () => AddRequested?.Invoke(), null, CanAdd != null && CanAdd());
    }

    private void BuildEdit(Item item)
    {
        MakeText(window, "建筑名称", item.name, 0, 178, 800, 70, 32);
        MakeText(window, "建筑介绍", string.IsNullOrEmpty(item.description) ? "暂无介绍" : item.description, 0, 30, 780, 190, 26);
        MakeText(window, "状态", message, 0, -132, 780, 64, 23);
        MakeButton(window, "编辑名称", "编辑名称", -200, -215, 250, 68, () => RenameRequested?.Invoke(item.id));
        MakeButton(window, "编辑介绍", "编辑介绍", 140, -215, 250, 68, () => DescriptionRequested?.Invoke(item.id));
        MakeButton(window, "返回列表", "返回列表", 0, -290, 180, 44, () => ShowList());
    }

    private void BuildDelete(Item item)
    {
        MakeText(window, "删除标题", "删除建筑“" + item.name + "”？", 0, 130, 800, 110, 32);
        MakeText(window, "删除说明", "将移除该建筑记录及图标，重启后也不会恢复。\n需要时可通过“新增建筑”重新添加。", 0, 0, 800, 130, 27);
        MakeText(window, "状态", message, 0, -130, 800, 75, 23);
        MakeButton(window, "取消删除", "取消", -190, -245, 240, 76, () => ShowList());
        MakeButton(window, "确认删除", "确认删除", 190, -245, 240, 76, () => DeleteRequested?.Invoke(item.id), new Color(0.52f, 0.11f, 0.15f), item.canDelete);
    }

    private RectTransform MakeRect(Transform parent, string objectName, float x, float y, float width, float height)
    {
        var rect = new GameObject(objectName, typeof(RectTransform)).GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = new Vector2(x, y);
        rect.sizeDelta = new Vector2(width, height);
        return rect;
    }

    private TMP_Text MakeText(Transform parent, string objectName, string value, float x, float y, float width, float height, float size)
    {
        var rect = MakeRect(parent, objectName, x, y, width, height);
        var text = rect.gameObject.AddComponent<TextMeshProUGUI>();
        text.font = font;
        text.text = value;
        text.richText = false;
        text.fontSize = size;
        text.enableAutoSizing = true;
        text.fontSizeMin = Mathf.Min(20f, size);
        text.fontSizeMax = size;
        text.alignment = TextAlignmentOptions.Center;
        text.enableWordWrapping = true;
        text.overflowMode = TextOverflowModes.Ellipsis;
        text.raycastTarget = false;
        text.color = new Color(0.93f, 0.96f, 1f);
        return text;
    }

    private RectTransform MakeButton(Transform parent, string objectName, string title, float x, float y, float width, float height,
        Action click, Color? tint = null, bool interactable = true)
    {
        var rect = MakeRect(parent, objectName, x, y, width, height);
        var image = rect.gameObject.AddComponent<Image>();
        var color = tint ?? new Color(0.04f, 0.29f, 0.39f);
        image.color = interactable ? color : new Color(0.14f, 0.16f, 0.19f);
        // Rect hit testing below is the single input path, preventing duplicate XR/UI clicks.
        image.raycastTarget = false;
        var button = rect.gameObject.AddComponent<Button>();
        button.targetGraphic = image;
        button.transition = Selectable.Transition.None;
        button.navigation = new Navigation { mode = Navigation.Mode.None };
        button.interactable = interactable;
        button.onClick.AddListener(() => click());
        MakeText(rect, "文字", title, 0, 0, width - 12, height - 6, 25);
        targets.Add(new Target { rect = rect, button = button, image = image, color = color });
        return rect;
    }

    public bool ProcessPointers(Ray right, bool rightClick, bool leftAvailable, Ray left, bool leftClick, bool rightAvailable = true)
    {
        bool wasOpen = IsOpen;
        actionTaken = false;
        foreach (var target in targets) target.hovered = false;
        bool rightHit = ProcessPointer(0, rightAvailable, right, rightClick);
        bool leftHit = ProcessPointer(1, leftAvailable, left, leftClick);
        foreach (var target in targets)
            if (target.image && target.button.interactable)
                target.image.color = target.hovered ? Color.Lerp(target.color, Color.white, 0.32f) : target.color;
        return wasOpen || IsOpen || rightHit || leftHit;
    }

    private bool ProcessPointer(int hand, bool available, Ray ray, bool click)
    {
        Target hit = null;
        float distance = 5f;
        if (available && enabledForStaff)
            foreach (var target in targets)
            {
                float current;
                if (target.rect && target.rect.gameObject.activeInHierarchy && HitRect(target.rect, ray, out current) && current < distance)
                { hit = target; distance = current; }
            }
        bool overWindow = false;
        float windowDistance;
        if (available && IsOpen && HitRect(window, ray, out windowDistance))
        { overWindow = true; if (hit == null) distance = windowDistance; }
        if (hit != null) hit.hovered = true;
        DrawRay(hand, available && enabledForStaff && (IsOpen || hit != null), ray, distance, hit != null);
        if (hit != null && click && !actionTaken)
        {
            actionTaken = true;
            if (hit.button.interactable) hit.button.onClick.Invoke();
        }
        return hit != null || overWindow;
    }

    private static bool HitRect(RectTransform rect, Ray ray, out float distance)
    {
        distance = 0;
        if (!new Plane(rect.forward, rect.position).Raycast(ray, out distance) || distance < 0.05f || distance > 10f) return false;
        Vector3 local = rect.InverseTransformPoint(ray.GetPoint(distance));
        return rect.rect.Contains(new Vector2(local.x, local.y));
    }

    private void DrawRay(int hand, bool visible, Ray ray, float distance, bool hovered)
    {
        if (!rays[hand] && visible)
        {
            var go = new GameObject(hand == 0 ? "Right Management Ray" : "Left Management Ray");
            go.transform.SetParent(transform, false);
            rays[hand] = go.AddComponent<LineRenderer>();
            rays[hand].useWorldSpace = true;
            rays[hand].positionCount = 2;
            rays[hand].startWidth = 0.004f;
            rays[hand].endWidth = 0.002f;
            if (rayMaterial) rays[hand].sharedMaterial = rayMaterial;
        }
        if (!rays[hand]) return;
        rays[hand].enabled = visible;
        if (!visible) return;
        rays[hand].startColor = rays[hand].endColor = hovered ? Color.yellow : Color.cyan;
        rays[hand].SetPosition(0, ray.origin);
        rays[hand].SetPosition(1, ray.GetPoint(distance));
    }

    public void HidePointers()
    { foreach (var ray in rays) if (ray) ray.enabled = false; }

    private static void DestroyUiObject(UnityEngine.Object value)
    {
        if (Application.isPlaying) Destroy(value);
        else DestroyImmediate(value);
    }

    private void OnDestroy()
    {
        if (window) DestroyUiObject(window.gameObject);
        if (entry) DestroyUiObject(entry.gameObject);
        if (cancelInput) DestroyUiObject(cancelInput.gameObject);
        if (instructionsSurface) instructionsSurface.SetActive(true);
    }
}
