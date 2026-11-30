using System;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit;

// One example building, stored in the calibrated sandbox coordinate system.
public class TwoPointCalibration : MonoBehaviour
{
    public Transform sandboxRoot;
    public ActionBasedController rightController;
    public Transform pointerTip;
    public TMP_Text instructions;
    public float minimumSeparation = 0.25f;
    public string buildingName = "示例建筑";
    [TextArea] public string buildingDescription = "这里是测试建筑，后续可以替换为学校介绍。";

    private const string SaveKey = "GBU_MR_ExampleBuilding_v1";
    private const float HoldDuration = 2f;
    private enum Phase { Origin, Direction, Capture, Explore }
    private Phase phase;
    private Vector3 pointA;
    private bool lastTrigger;
    private bool lastGrip;
    private bool holdHandled;
    private float gripStarted;
    private GameObject marker;
    private Collider markerCollider;
    private LineRenderer rayLine;
    private Transform head;
    private string persistentError;

    [Serializable] private class BuildingRecord
    {
        public int version = 1;
        public float x, y, z;
    }

    private void Start()
    {
        if (Camera.main != null) head = Camera.main.transform;
        Show("校准 1/2\n指针对准 A 点，按右手扳机");
    }

    private void Update()
    {
        if (!sandboxRoot || !rightController || !pointerTip || !instructions)
        {
            Show("校准设置不完整");
            return;
        }
        InputAction trigger = rightController.activateAction.action;
        InputAction grip = rightController.selectAction.action;
        if (trigger == null || !trigger.enabled || grip == null || !grip.enabled)
        {
            Show("右手手柄不可用，请检查连接");
            return;
        }
        InputAction tracked = rightController.isTrackedAction.action;
        if (tracked != null && tracked.enabled && !tracked.IsPressed())
        {
            lastTrigger = trigger.IsPressed();
            lastGrip = grip.IsPressed();
            Show("右手手柄未追踪，请检查连接");
            return;
        }
        bool triggerDown = trigger.IsPressed();
        bool gripDown = grip.IsPressed();
        if (gripDown && !lastGrip) { gripStarted = Time.unscaledTime; holdHandled = false; }
        if (gripDown && !holdHandled && Time.unscaledTime - gripStarted >= HoldDuration)
        {
            holdHandled = true;
            RestartCalibration();
        }
        if (!gripDown && lastGrip && !holdHandled && phase == Phase.Explore)
        {
            phase = Phase.Capture;
            Show("重新记录建筑\n指针对准建筑，按右手扳机");
        }
        if (triggerDown && !lastTrigger && !gripDown) OnTrigger();
        lastGrip = gripDown;
        lastTrigger = triggerDown;
        UpdateRay();
        if (marker && marker.activeSelf && head)
        {
            Transform label = marker.transform.Find("Label");
            if (label) label.rotation = Quaternion.LookRotation(label.position - head.position, Vector3.up);
        }
    }

    private void OnTrigger()
    {
        if (phase == Phase.Origin)
        {
            pointA = pointerTip.position;
            phase = Phase.Direction;
            Show("校准 2/2\n指针对准 B 点，按右手扳机");
        }
        else if (phase == Phase.Direction)
        {
            Vector3 d = pointerTip.position - pointA;
            d.y = 0;
            if (d.magnitude < minimumSeparation) { Show("两点太近，请移动到 B 点重试"); return; }
            float yaw = Mathf.Atan2(-d.z, d.x) * Mathf.Rad2Deg;
            sandboxRoot.SetPositionAndRotation(pointA, Quaternion.Euler(0, yaw, 0));
            if (LoadBuilding())
            {
                phase = Phase.Explore;
                Show("校准完成，已恢复示例建筑\n射线指向标记，按扳机查看");
            }
            else
            {
                phase = Phase.Capture;
                Show(persistentError ?? "校准完成\n指针对准建筑，按扳机记录");
            }
        }
        else if (phase == Phase.Capture)
        {
            Vector3 local = sandboxRoot.InverseTransformPoint(pointerTip.position);
            if (!SaveBuilding(local)) return;
            PlaceMarker(local);
            phase = Phase.Explore;
            Show("建筑位置已保存\n射线指向标记，按扳机查看");
        }
        else if (phase == Phase.Explore)
        {
            Ray ray = new Ray(rightController.transform.position, rightController.transform.forward);
            RaycastHit hit;
            if (markerCollider && markerCollider.Raycast(ray, out hit, 10f))
                Show(buildingName + "\n" + buildingDescription + "\n短按握键重记，长按重新校准");
            else Show("请将射线指向建筑标记\n短按握键重记，长按重新校准");
        }
    }

    private void RestartCalibration()
    {
        phase = Phase.Origin;
        if (marker) marker.SetActive(false);
        Show("重新校准 1/2\n指针对准 A 点，按右手扳机");
    }

    private bool SaveBuilding(Vector3 local)
    {
        try
        {
            var data = new BuildingRecord { x = local.x, y = local.y, z = local.z };
            PlayerPrefs.SetString(SaveKey, JsonUtility.ToJson(data));
            PlayerPrefs.Save();
            persistentError = null;
            return true;
        }
        catch (Exception e)
        {
            Debug.LogError("Failed to save building point: " + e);
            Show("保存失败，请检查设备空间后重试");
            return false;
        }
    }

    private bool LoadBuilding()
    {
        persistentError = null;
        if (!PlayerPrefs.HasKey(SaveKey)) return false;
        try
        {
            var data = JsonUtility.FromJson<BuildingRecord>(PlayerPrefs.GetString(SaveKey));
            if (data == null || data.version != 1 || float.IsNaN(data.x) || float.IsNaN(data.y) || float.IsNaN(data.z) || float.IsInfinity(data.x) || float.IsInfinity(data.y) || float.IsInfinity(data.z))
                throw new Exception("Invalid building record");
            PlaceMarker(new Vector3(data.x, data.y, data.z));
            return true;
        }
        catch (Exception e)
        {
            Debug.LogError("Failed to read building point: " + e);
            persistentError = "读取建筑失败\n指针对准建筑，按扳机重新记录";
            return false;
        }
    }

    private void PlaceMarker(Vector3 local)
    {
        if (!marker)
        {
            marker = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            marker.name = "Example Building Marker";
            marker.transform.SetParent(sandboxRoot, false);
            marker.transform.localScale = Vector3.one * 0.12f;
            markerCollider = marker.GetComponent<Collider>();
            var r = marker.GetComponent<Renderer>();
            r.material.color = new Color(0.1f, 0.85f, 1f);
            var label = new GameObject("Label", typeof(RectTransform), typeof(Canvas));
            label.transform.SetParent(marker.transform, false);
            label.transform.localPosition = new Vector3(0, 1.2f, 0);
            label.transform.localScale = Vector3.one * 0.0125f;
            var canvas = label.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            label.GetComponent<RectTransform>().sizeDelta = new Vector2(300, 70);
            var labelObject = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI));
            labelObject.transform.SetParent(label.transform, false);
            var rect = labelObject.GetComponent<RectTransform>();
            rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero; rect.offsetMax = Vector2.zero;
            var text = labelObject.GetComponent<TextMeshProUGUI>();
            text.font = instructions.font; text.fontSharedMaterial = instructions.fontSharedMaterial;
            text.text = buildingName; text.fontSize = 40; text.alignment = TextAlignmentOptions.Center;
            text.color = Color.white; text.enableWordWrapping = false;
        }
        marker.transform.localPosition = local + Vector3.up * 0.12f;
        marker.SetActive(true);
    }

    private void UpdateRay()
    {
        if (!rayLine)
        {
            var go = new GameObject("Building Selection Ray");
            go.transform.SetParent(rightController.transform, false);
            rayLine = go.AddComponent<LineRenderer>();
            rayLine.useWorldSpace = true; rayLine.positionCount = 2;
            rayLine.startWidth = 0.006f; rayLine.endWidth = 0.003f;
            var shader = Shader.Find("Sprites/Default");
            if (shader) rayLine.material = new Material(shader);
            rayLine.startColor = rayLine.endColor = Color.cyan;
        }
        rayLine.enabled = phase == Phase.Explore;
        if (rayLine.enabled)
        {
            Vector3 start = rightController.transform.position;
            Vector3 direction = rightController.transform.forward;
            RaycastHit hit;
            float distance = markerCollider && markerCollider.Raycast(new Ray(start, direction), out hit, 10f) ? hit.distance : 5f;
            rayLine.SetPosition(0, start); rayLine.SetPosition(1, start + direction * distance);
        }
    }

    private void Show(string message)
    {
        if (instructions) instructions.text = message;
    }
}
