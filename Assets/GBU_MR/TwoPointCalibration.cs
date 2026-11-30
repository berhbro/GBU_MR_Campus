using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit;

// Staff authoring prototype. Persistent points require the SAME physical A/B frame.
public class TwoPointCalibration : MonoBehaviour
{
    public Transform sandboxRoot;
    public ActionBasedController rightController;
    public Transform pointerTip;
    public TMP_Text instructions;
    public CampusBuildingCatalog catalog;
    public Material laserMaterial;
    public float minimumSeparation = 0.25f;

    private const string SaveKey = "GBU_MR_Buildings_v2";
    private const string LegacyKey = "GBU_MR_ExampleBuilding_v1";
    private enum Phase { Height, Origin, Direction, Capture, Explore }
    private Phase phase;
    private Vector3 pointA;
    private float planeHeight;
    private bool lastTrigger, lastGrip, holdHandled, trackingLost;
    private float gripStarted;
    private int captureIndex;
    private CampusPointData data = new CampusPointData();
    private readonly Dictionary<string, CampusBuildingMarker> markers = new Dictionary<string, CampusBuildingMarker>();
    private LineRenderer rayLine;
    private GameObject rayTarget;
    private Material targetMaterial;
    private Transform head;
    private string status;
    private bool saveBlocked;

    [Serializable] private class LegacyRecord { public int version; public float x, y, z; }

    private void Start()
    {
        if (Camera.main) head = Camera.main.transform;
        if (sandboxRoot)
        {
            // Reference balls belong to calibration diagnostics, not visitor content.
            foreach (Transform child in sandboxRoot)
                if (child.name.StartsWith("Reference_", StringComparison.Ordinal)) child.gameObject.SetActive(false);
        }
        LoadPoints();
        Show("设置参考高度\n将手柄小球放在沙盘边缘，按扳机");
    }

    private void Update()
    {
        string error;
        if (!sandboxRoot || !rightController || !pointerTip || !instructions || !catalog)
        { Show("校准设置不完整，请检查场景引用"); return; }
        if (!catalog.Validate(out error)) { Show(error); return; }
        InputAction trigger = rightController.activateAction.action;
        InputAction grip = rightController.selectAction.action;
        if (trigger == null || !trigger.enabled || grip == null || !grip.enabled)
        { HideRay(); Show("右手手柄不可用，请检查连接"); return; }

        InputAction tracked = rightController.isTrackedAction.action;
        if (tracked != null && tracked.enabled && !tracked.IsPressed())
        {
            lastTrigger = trigger.IsPressed(); lastGrip = grip.IsPressed();
            holdHandled = true; trackingLost = true;
            HideRay(); SetText("右手手柄未追踪，请检查连接"); return;
        }
        if (trackingLost)
        {
            trackingLost = false;
            lastTrigger = trigger.IsPressed(); lastGrip = grip.IsPressed();
            holdHandled = true;
            SetText(status);
        }

        bool triggerDown = trigger.IsPressed(), gripDown = grip.IsPressed();
        if (gripDown && !lastGrip) { gripStarted = Time.unscaledTime; holdHandled = false; }
        if (gripDown && !holdHandled && Time.unscaledTime - gripStarted >= 2f)
        { holdHandled = true; RestartCalibration(); }
        if (!gripDown && lastGrip && !holdHandled)
        {
            if (phase == Phase.Explore)
            { captureIndex = FirstMissing(); if (captureIndex < 0) captureIndex = 0; phase = Phase.Capture; ShowCapture(); }
            else if (phase == Phase.Capture)
            { captureIndex = (captureIndex + 1) % catalog.buildings.Count; ShowCapture(); }
        }
        if (triggerDown && !lastTrigger && !gripDown) OnTrigger();
        lastGrip = gripDown; lastTrigger = triggerDown;
        UpdateRay();
        foreach (var marker in markers.Values) if (marker) marker.FaceCamera(head);
    }

    private void OnTrigger()
    {
        if (phase == Phase.Height)
        {
            planeHeight = pointerTip.position.y;
            phase = Phase.Origin;
            Show("激光校准 1/2\n将光点对准 A 点，按扳机"); return;
        }
        if (phase == Phase.Explore)
        {
            float distance;
            var marker = FindHit(out distance);
            if (!marker) { ShowExplore("请将射线指向建筑标记"); return; }
            captureIndex = catalog.buildings.FindIndex(b => b.id == marker.BuildingId);
            var building = catalog.buildings[captureIndex];
            Show(building.displayName + "\n" + building.description + "\n短按握键进入采集，长按两秒重新校准"); return;
        }

        Vector3 point;
        if (!TryGetSurfacePoint(out point)) { Show("请向下指向参考面，确保光点可见"); return; }
        if (phase == Phase.Origin)
        {
            pointA = point; phase = Phase.Direction;
            Show("激光校准 2/2\n将光点对准 B 点，按扳机"); return;
        }
        if (phase == Phase.Direction)
        {
            Vector3 direction = point - pointA;
            if (direction.magnitude < minimumSeparation) { Show("两点太近，请移动到 B 点重试"); return; }
            float yaw = Mathf.Atan2(-direction.z, direction.x) * Mathf.Rad2Deg;
            sandboxRoot.SetPositionAndRotation(pointA, Quaternion.Euler(0, yaw, 0));
            RestoreMarkers();
            // Existing records open in preview, so the author can verify alignment first.
            if (RecordedCount() > 0 || saveBlocked)
            { phase = Phase.Explore; ShowExplore(saveBlocked ? "保存数据异常，已阻止覆盖，请联系开发人员" : "校准完成，已恢复建筑标记"); }
            else { phase = Phase.Capture; captureIndex = 0; ShowCapture(); }
            return;
        }
        if (phase == Phase.Capture)
        {
            if (!SavePoint(catalog.buildings[captureIndex].id, sandboxRoot.InverseTransformPoint(point))) return;
            PlaceMarker(captureIndex);
            int next = FirstMissing();
            if (next < 0) { phase = Phase.Explore; ShowExplore("全部建筑位置已保存"); }
            else { captureIndex = next; ShowCapture("位置已保存\n"); }
        }
    }

    private void RestartCalibration()
    {
        phase = Phase.Height;
        foreach (var marker in markers.Values) if (marker) marker.gameObject.SetActive(false);
        Show("重新设置参考高度\n将手柄小球放在沙盘边缘，按扳机");
    }

    private int FirstMissing()
    {
        for (int i = 0; i < catalog.buildings.Count; i++)
        { Vector3 position; if (!data.TryGet(catalog.buildings[i].id, out position)) return i; }
        return -1;
    }

    private int RecordedCount()
    {
        int count = 0;
        foreach (var building in catalog.buildings)
        { Vector3 position; if (data.TryGet(building.id, out position)) count++; }
        return count;
    }

    private void ShowCapture(string prefix = "")
    {
        Vector3 position;
        bool exists = data.TryGet(catalog.buildings[captureIndex].id, out position);
        Show(prefix + "采集 " + (captureIndex + 1) + "/" + catalog.buildings.Count + "：" + catalog.buildings[captureIndex].displayName +
             (exists ? "（重记）" : "") + "\n光点对准建筑底部，按扳机保存\n短按握键切换建筑；长按两秒重新校准");
    }

    private void ShowExplore(string message)
    {
        Show(message + "\n已记录 " + RecordedCount() + "/" + catalog.buildings.Count + " 栋\n射线点击查看；短按握键采集；长按重新校准");
    }

    private void LoadPoints()
    {
        try
        {
            if (PlayerPrefs.HasKey(SaveKey))
            {
                CampusPointData loaded;
                if (!CampusPointData.TryParse(PlayerPrefs.GetString(SaveKey), out loaded)) throw new Exception("Invalid multi-building data");
                data = loaded;
            }
            else if (PlayerPrefs.HasKey(LegacyKey) && catalog && catalog.buildings.Count > 0)
            {
                var legacy = JsonUtility.FromJson<LegacyRecord>(PlayerPrefs.GetString(LegacyKey));
                if (legacy == null || legacy.version != 1 || !CampusPointData.IsFinite(new Vector3(legacy.x, legacy.y, legacy.z)))
                    throw new Exception("Invalid legacy point");
                // Keep the original single-building record intact as a backup.
                data.Set(catalog.buildings[0].id, new Vector3(legacy.x, legacy.y, legacy.z));
            }
        }
        catch (Exception e)
        {
            saveBlocked = true;
            Debug.LogError("Building positions could not be loaded; original data retained. " + e.Message);
        }
    }

    private bool SavePoint(string id, Vector3 local)
    {
        if (saveBlocked) { Show("保存数据异常，已阻止覆盖，请联系开发人员"); return false; }
        if (!CampusPointData.IsFinite(local)) return false;
        try
        {
            // Save a candidate before altering the active in-memory record.
            var candidate = JsonUtility.FromJson<CampusPointData>(JsonUtility.ToJson(data));
            candidate.Set(id, local);
            PlayerPrefs.SetString(SaveKey, JsonUtility.ToJson(candidate));
            PlayerPrefs.Save();
            data = candidate;
            return true;
        }
        catch (Exception e)
        { Debug.LogError("Building position save failed: " + e.Message); Show("保存失败，请检查设备空间后重试"); return false; }
    }

    private void RestoreMarkers()
    {
        foreach (var marker in markers.Values) if (marker) marker.gameObject.SetActive(false);
        for (int i = 0; i < catalog.buildings.Count; i++) PlaceMarker(i);
    }

    private void PlaceMarker(int index)
    {
        var building = catalog.buildings[index];
        Vector3 local;
        if (!data.TryGet(building.id, out local)) return;
        CampusBuildingMarker marker;
        if (!markers.TryGetValue(building.id, out marker) || !marker)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = "Building_" + building.id;
            go.transform.SetParent(sandboxRoot, false);
            marker = go.AddComponent<CampusBuildingMarker>();
            marker.Initialize(building, instructions.font);
            markers[building.id] = marker;
        }
        marker.transform.localPosition = local + Vector3.up * building.labelHeight;
        marker.gameObject.SetActive(true);
    }

    private CampusBuildingMarker FindHit(out float distance)
    {
        distance = 10f;
        var ray = new Ray(rightController.transform.position, rightController.transform.forward);
        CampusBuildingMarker nearest = null;
        foreach (var marker in markers.Values)
        {
            RaycastHit hit;
            if (marker && marker.gameObject.activeInHierarchy && marker.HitArea && marker.HitArea.Raycast(ray, out hit, distance))
            { distance = hit.distance; nearest = marker; }
        }
        return nearest;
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
            if (laserMaterial) rayLine.sharedMaterial = laserMaterial;
            rayLine.startColor = rayLine.endColor = Color.cyan;
            rayTarget = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            rayTarget.name = "Calibration Laser Target";
            rayTarget.transform.localScale = Vector3.one * 0.04f;
            var collider = rayTarget.GetComponent<Collider>();
            collider.enabled = false;
            if (Application.isPlaying) Destroy(collider); else DestroyImmediate(collider);
            var targetRenderer = rayTarget.GetComponent<Renderer>();
            targetMaterial = new Material(targetRenderer.sharedMaterial);
            targetRenderer.sharedMaterial = targetMaterial;
            targetMaterial.color = Color.cyan;
        }
        bool surfaceMode = phase == Phase.Origin || phase == Phase.Direction || phase == Phase.Capture;
        rayLine.enabled = phase == Phase.Explore || surfaceMode;
        Vector3 point = Vector3.zero;
        bool surfaceHit = surfaceMode && TryGetSurfacePoint(out point);
        rayTarget.SetActive(surfaceHit);
        if (surfaceHit) rayTarget.transform.position = point;
        var pointerRenderer = pointerTip.GetComponent<Renderer>();
        if (pointerRenderer) pointerRenderer.enabled = phase == Phase.Height;
        float distance;
        var hovered = phase == Phase.Explore ? FindHit(out distance) : null;
        foreach (var marker in markers.Values) if (marker) marker.SetHovered(marker == hovered);
        if (rayLine.enabled)
        {
            var start = rightController.transform.position;
            distance = surfaceHit ? Vector3.Distance(start, point) : 5f;
            if (hovered) { float hitDistance; FindHit(out hitDistance); distance = hitDistance; }
            rayLine.SetPosition(0, start);
            rayLine.SetPosition(1, start + rightController.transform.forward * distance);
        }
    }

    private bool TryGetSurfacePoint(out Vector3 point)
    {
        point = Vector3.zero;
        var ray = new Ray(rightController.transform.position, rightController.transform.forward);
        if (ray.direction.y > -0.08f) return false;
        float distance = (planeHeight - ray.origin.y) / ray.direction.y;
        if (distance < 0.1f || distance > 10f) return false;
        point = ray.GetPoint(distance);
        return true;
    }

    private void HideRay()
    {
        if (rayLine) rayLine.enabled = false;
        if (rayTarget) rayTarget.SetActive(false);
    }

    private void Show(string message) { status = message; SetText(message); }
    private void SetText(string message) { if (instructions) instructions.text = message; }

    private void OnDestroy()
    {
        if (rayTarget) { if (Application.isPlaying) Destroy(rayTarget); else DestroyImmediate(rayTarget); }
        if (rayLine) { if (Application.isPlaying) Destroy(rayLine.gameObject); else DestroyImmediate(rayLine.gameObject); }
        if (targetMaterial) { if (Application.isPlaying) Destroy(targetMaterial); else DestroyImmediate(targetMaterial); }
    }
}
