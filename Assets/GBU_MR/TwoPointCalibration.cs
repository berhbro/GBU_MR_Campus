using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR;
using Unity.XR.PXR;
using System.Threading.Tasks;

// Staff authoring prototype. Persistent points require the SAME physical A/B frame.
public class TwoPointCalibration : MonoBehaviour
{
    public Transform sandboxRoot;
    public ActionBasedController rightController;
    public Transform pointerTip;
    public TMP_Text instructions;
    public CampusBuildingCatalog catalog;
    public Material laserMaterial;
    public Sprite buildingMarkerSprite;
    public Sprite buildingMarkerHoverSprite;
    public Sprite buildingMarkerStemSprite;
    public float minimumSeparation = 0.25f;

    private const string SaveKey = "GBU_MR_Buildings_v2";
    private const string AnchorKey = "GBU_MR_SandboxAnchor_v2";
    private const string OldAnchorKey = "GBU_MR_SandboxAnchor_v1";
    private const string FramePendingKey = "GBU_MR_FramePending_v1";
    private const string CustomKey = "GBU_MR_CustomBuildings_v1";
    private const string LegacyKey = "GBU_MR_ExampleBuilding_v1";
    private enum Phase { Height, Origin, Direction, VerifyA, VerifyB, CheckCChoose, CheckCRepeat, Capture, Explore, ManagementPanel, StaffMenu, ConfirmCalibration, RestoringAnchor, RestoreFailed }
    private Phase phase = Phase.RestoringAnchor;
    private Vector3 pointA, pointB, pointC;
    private float repeatA;
    private float planeHeight;
    private bool lastTrigger, lastGrip, holdHandled, trackingLost, inputNotReady, poseNotReady;
    private float gripStarted, staffHoldStarted;
    private bool staffHoldActive, staffHoldHandled;
    private bool visitorCardOpen;
    private int captureIndex;
    private CampusPointData data = new CampusPointData();
    private readonly Dictionary<string, CampusBuildingMarker> markers = new Dictionary<string, CampusBuildingMarker>();
    private LineRenderer rayLine;
    private GameObject rayTarget, referenceA, referenceB;
    private Material referenceMaterial;
    private Material targetMaterial;
    private Transform head;
    private string status, calibrationResult;
    private string anchorProviderFailure, anchorLocateFailure;
    private bool saveBlocked;
    private bool unknownSavedIds, customSaveBlocked, lastAdd, lastRename, lastVisitor;
    private bool visitorMode, calibrationChanged, anchorBusy, anchorLost, lastLeftTrigger, anchorSaveQueued;
    private bool developerMode;
    private int cleanedUncalibratedCount;
    private string selectedBuildingId;
    private bool movingSelectedBuilding;
    private ulong anchorHandle;
    private int anchorGeneration;
    private CustomData custom = new CustomData();
    private TouchScreenKeyboard nameKeyboard;
    private string editingId;
    private bool editingNew, editingDescription;
    private BuildingManagementPanel buildingPanel;
    private Phase phaseBeforePanel;
    private string statusBeforePanel;

    [Serializable] private class CustomData
    {
        public int version = 1;
        public List<CustomBuilding> buildings = new List<CustomBuilding>();
        public List<string> deletedIds = new List<string>();
        public bool uncalibratedEntriesCleaned;
    }
    [Serializable] private class CustomBuilding { public string id, name, description; public bool isCustom, hasPosition, hasDescription; public Vector3 position; }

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
        // Referenced Input Actions are not automatically enabled by ActionBasedController.
        // Enable the shared asset if the scene's Input Action Manager is absent.
        if (rightController)
        {
            var position = rightController.positionAction.action;
            var asset = position != null && position.actionMap != null ? position.actionMap.asset : null;
            if (asset != null && !position.enabled) asset.Enable();
        }
        // Clone catalog so changes in Play mode never mutate the project asset.
        if (catalog) catalog = Instantiate(catalog);
        LoadPoints();
        LoadCustomBuildings();
        CleanupUncalibratedBuildings();
        InitializeBuildingPanel();
        HideRay();
        Show("正在检查已保存的沙盘位置，请稍候");
        TryRestoreAnchor();
    }

    private void Update()
    {
        string error;
        if (!sandboxRoot || !rightController || !pointerTip || !instructions || !catalog)
        { Show("校准设置不完整，请检查场景引用"); return; }
        if (!catalog.Validate(out error)) { Show(error); return; }
        if (nameKeyboard != null) { UpdateNameKeyboard(); return; }
        if (anchorHandle != 0 && !UpdateAnchorPose())
        {
            InputAction recoveryGrip = rightController.selectAction.action;
            bool held;
            TryReadButton(recoveryGrip, InputDevices.GetDeviceAtXRNode(XRNode.RightHand), UnityEngine.XR.CommonUsages.gripButton, out held);
            if (held && !lastGrip) gripStarted = Time.unscaledTime;
            if (held && Time.unscaledTime - gripStarted >= 2f) { holdHandled = true; RestartCalibration(); }
            lastGrip = held;
            return;
        }
        InputAction trigger = rightController.activateAction.action;
        InputAction grip = rightController.selectAction.action;
        var device = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
        bool triggerDown, gripDown;
        bool hasTrigger = TryReadButton(trigger, device, UnityEngine.XR.CommonUsages.triggerButton, out triggerDown);
        bool hasGrip = TryReadButton(grip, device, UnityEngine.XR.CommonUsages.gripButton, out gripDown);
        if (!hasTrigger || !hasGrip)
        {
            HideRay();
            inputNotReady = true;
            SetText(!device.isValid ? "等待右手手柄连接和输入初始化" :
                !hasTrigger && !hasGrip ? "右手输入未就绪：扳机和握键" : !hasTrigger ? "右手扳机输入未就绪" : "右手握键输入未就绪");
            return;
        }
        if (inputNotReady)
        {
            inputNotReady = false;
            lastTrigger = triggerDown; lastGrip = gripDown;
            holdHandled = true;
            SetText(status);
        }

        InputAction tracked = rightController.isTrackedAction.action;
        bool isTracked = true;
        if (tracked != null && tracked.enabled && tracked.controls.Count > 0) isTracked = tracked.IsPressed();
        else if (device.isValid)
        {
            bool deviceTracked;
            if (device.TryGetFeatureValue(UnityEngine.XR.CommonUsages.isTracked, out deviceTracked)) isTracked = deviceTracked;
        }
        if (!isTracked)
        {
            lastTrigger = triggerDown; lastGrip = gripDown;
            holdHandled = true; trackingLost = true;
            HideRay(); SetText("右手手柄暂未追踪，请让手柄处于可见范围"); return;
        }
        if (trackingLost)
        {
            trackingLost = false;
            lastTrigger = triggerDown; lastGrip = gripDown;
            holdHandled = true;
            SetText(status);
        }
        if (!UpdateRightHandPose(device))
        {
            poseNotReady = true;
            HideRay();
            SetText("等待右手手柄位置和方向，暂不进行标定");
            return;
        }
        if (poseNotReady)
        {
            poseNotReady = false;
            lastTrigger = triggerDown; lastGrip = gripDown;
            holdHandled = true;
            SetText(status);
        }

        bool addDown = false, renameDown = false, visitorDown = false, leftTriggerDown = false;
        var leftDevice = InputDevices.GetDeviceAtXRNode(XRNode.LeftHand);
        if (leftDevice.isValid)
        {
            leftDevice.TryGetFeatureValue(UnityEngine.XR.CommonUsages.primaryButton, out visitorDown);
            leftDevice.TryGetFeatureValue(UnityEngine.XR.CommonUsages.triggerButton, out leftTriggerDown);
        }
        if (device.isValid)
        {
            device.TryGetFeatureValue(UnityEngine.XR.CommonUsages.primaryButton, out addDown);
            device.TryGetFeatureValue(UnityEngine.XR.CommonUsages.secondaryButton, out renameDown);
        }
        RefreshBuildingPanelVisibility();
        Ray leftUiRay;
        bool leftUiAvailable = TryGetLeftRay(leftDevice, out leftUiRay);
        if (CanManageBuildings && buildingPanel.ProcessPointers(
            new Ray(rightController.transform.position, rightController.transform.forward), triggerDown && !lastTrigger,
            leftUiAvailable, leftUiRay, leftTriggerDown && !lastLeftTrigger))
        {
            // UI clicks are consumed here and never also capture a point or select a building.
            lastGrip = gripDown; lastTrigger = triggerDown; lastLeftTrigger = leftTriggerDown;
            lastAdd = addDown; lastRename = renameDown; lastVisitor = visitorDown;
            HideRay(false);
            foreach (var marker in markers.Values) if (marker) marker.FaceCamera(head);
            return;
        }
        bool leftGrip = false;
        if (leftDevice.isValid) leftDevice.TryGetFeatureValue(UnityEngine.XR.CommonUsages.gripButton, out leftGrip);
        if (leftGrip && gripDown)
        {
            if (!staffHoldActive) { staffHoldActive = true; staffHoldHandled = false; staffHoldStarted = Time.unscaledTime; }
            if (!staffHoldHandled && Time.unscaledTime - staffHoldStarted >= 2f)
            {
                staffHoldHandled = true; developerMode = true; visitorMode = false; visitorCardOpen = false;
                RefreshBuildingPanelVisibility();
                phase = Phase.StaffMenu; ShowStaffMenu();
            }
            lastGrip = gripDown; lastTrigger = triggerDown; lastLeftTrigger = leftTriggerDown;
            lastAdd = addDown; lastRename = renameDown; lastVisitor = visitorDown;
            HideRay(); return;
        }
        if (staffHoldActive)
        {
            staffHoldActive = false;
            holdHandled = true;
            lastGrip = gripDown;
        }
        if (phase == Phase.ConfirmCalibration)
        {
            if (addDown && !lastAdd) RestartCalibration();
            else if (renameDown && !lastRename) { phase = Phase.StaffMenu; ShowStaffMenu("已取消重新标定\n"); }
            lastGrip = gripDown; lastTrigger = triggerDown; lastLeftTrigger = leftTriggerDown;
            lastAdd = addDown; lastRename = renameDown; lastVisitor = visitorDown;
            HideRay(); return;
        }
        if (phase == Phase.StaffMenu)
        {
            if (triggerDown && !lastTrigger) TryRestoreAnchor();
            else if (leftTriggerDown && !lastLeftTrigger)
            {
                phase = Phase.ConfirmCalibration;
                Show("确认重新标定？\n建筑位置保留；需重新设置高度及 A/B\n右手 A：确认    右手 B：取消");
            }
            else if (visitorDown && !lastVisitor)
            {
                if (calibrationChanged && !anchorBusy) { phase = Phase.Explore; ExitDeveloperMode(); SaveAnchor(); }
                else if (anchorHandle == 0) { ShowStaffMenu("请先完成沙盘定位\n"); }
                else { phase = Phase.Explore; ExitDeveloperMode(); visitorCardOpen = false; ShowExplore("欢迎参观大湾区大学"); }
            }
            lastGrip = gripDown; lastTrigger = triggerDown; lastLeftTrigger = leftTriggerDown;
            lastAdd = addDown; lastRename = renameDown; lastVisitor = visitorDown;
            HideRay(); return;
        }
        lastLeftTrigger = leftTriggerDown;
        lastVisitor = visitorDown;
        if (visitorMode)
        {
            if (triggerDown && !lastTrigger) OnTrigger();
            if (renameDown && !lastRename && visitorCardOpen)
            { visitorCardOpen = false; ShowExplore("欢迎参观大湾区大学"); }
            lastAdd = addDown; lastRename = renameDown;
            lastTrigger = triggerDown; lastGrip = gripDown;
            UpdateRay();
            foreach (var marker in markers.Values) if (marker) marker.FaceCamera(head);
            return;
        }
        lastAdd = addDown; lastRename = renameDown;
        if (gripDown && !lastGrip) { gripStarted = Time.unscaledTime; holdHandled = false; }
        if (gripDown && !holdHandled && Time.unscaledTime - gripStarted >= 2f)
        {
            holdHandled = true;
            phase = Phase.ConfirmCalibration;
            Show("确认重新标定？\n建筑位置保留；需重新设置高度及 A/B\n右手 A：确认    右手 B：取消");
            HideRay();
            lastGrip = gripDown; lastTrigger = triggerDown; lastAdd = addDown; lastRename = renameDown;
            return;
        }
        if (!gripDown && lastGrip && !holdHandled)
        {
            if (phase == Phase.CheckCChoose || phase == Phase.CheckCRepeat)
            { CompleteCalibration("未进行 C 点重复检查"); }
        }
        if (triggerDown && !lastTrigger && !gripDown) OnTrigger();
        lastGrip = gripDown; lastTrigger = triggerDown;
        UpdateRay();
        UpdateDiagnostics();
        foreach (var marker in markers.Values) if (marker) marker.FaceCamera(head);
    }

    // Controller coordinates are relative to its XR Origin camera-offset parent.
    // A working button alone does not imply that the hand pose is being updated.
    private bool UpdateRightHandPose(UnityEngine.XR.InputDevice device)
    {
        InputAction positionAction = rightController.positionAction.action;
        InputAction rotationAction = rightController.rotationAction.action;
        InputAction trackedAction = rightController.isTrackedAction.action;
        if (positionAction != null && positionAction.enabled && positionAction.controls.Count > 0 &&
            rotationAction != null && rotationAction.enabled && rotationAction.controls.Count > 0 &&
            trackedAction != null && trackedAction.enabled && trackedAction.controls.Count > 0 && trackedAction.IsPressed())
        {
            Vector3 actionPosition = positionAction.ReadValue<Vector3>();
            Quaternion actionRotation = rotationAction.ReadValue<Quaternion>();
            float actionMagnitude = actionRotation.x * actionRotation.x + actionRotation.y * actionRotation.y + actionRotation.z * actionRotation.z + actionRotation.w * actionRotation.w;
            if (CampusPointData.IsFinite(actionPosition) && !float.IsNaN(actionMagnitude) && !float.IsInfinity(actionMagnitude) && actionMagnitude >= 0.0001f)
            {
                rightController.transform.localPosition = actionPosition;
                rightController.transform.localRotation = actionRotation;
                return true;
            }
        }
        Vector3 position;
        Quaternion rotation;
        if (device.isValid &&
            device.TryGetFeatureValue(UnityEngine.XR.CommonUsages.devicePosition, out position) &&
            device.TryGetFeatureValue(UnityEngine.XR.CommonUsages.deviceRotation, out rotation))
        {
            float magnitude = rotation.x * rotation.x + rotation.y * rotation.y + rotation.z * rotation.z + rotation.w * rotation.w;
            if (CampusPointData.IsFinite(position) && !float.IsNaN(magnitude) && !float.IsInfinity(magnitude) && magnitude >= 0.0001f)
            {
                rightController.transform.localPosition = position;
                rightController.transform.localRotation = rotation;
                return true;
            }
        }
        return false;
    }

    // Referenced Input Actions may not be enabled even while XR tracking works.
    // Read each physical button only if its action is missing or has no active controls.
    private static bool TryReadButton(InputAction action, UnityEngine.XR.InputDevice device, InputFeatureUsage<bool> usage, out bool pressed)
    {
        if (action != null && action.enabled && action.controls.Count > 0)
        { pressed = action.IsPressed(); return true; }
        if (device.isValid && device.TryGetFeatureValue(usage, out pressed)) return true;
        pressed = false;
        return false;
    }

    private void OnTrigger()
    {
        // Restoring a saved frame must never be cancelled by a normal selection click.
        // Manual replacement still goes through the developer's calibration confirmation.
        if (phase == Phase.RestoringAnchor || phase == Phase.RestoreFailed) return;
        if (phase == Phase.Height)
        {
            // A new frame must not be paired with a previously saved anchor after a restart.
            try { PlayerPrefs.SetInt(FramePendingKey, 1); PlayerPrefs.Save(); }
            catch (Exception e) { Debug.LogError("Could not protect previous frame: " + e.Message); Show("无法记录标定状态，请检查设备存储"); return; }
            anchorGeneration++;
            planeHeight = pointerTip.position.y;
            phase = Phase.Origin;
            Show("标定 A 点\n光点对准固定 A 点，按扳机"); return;
        }
        if (phase == Phase.Explore)
        {
            float distance;
            var marker = FindHit(out distance);
            if (!marker) { ShowExplore("请将射线指向建筑标记"); return; }
            captureIndex = catalog.buildings.FindIndex(b => b.id == marker.BuildingId);
            var building = catalog.buildings[captureIndex];
            if (visitorMode)
            {
                visitorCardOpen = true;
                Show("【 " + building.displayName + " 】\n\n" + (string.IsNullOrWhiteSpace(building.description) ? "暂无介绍" : building.description) + "\n\n右手 B 关闭 · 指向其他建筑查看");
            }
            else Show(building.displayName + "\n" + (string.IsNullOrWhiteSpace(building.description) ? "暂无介绍" : building.description) +
                (CanManageBuildings ? "\n点击“建筑管理”编辑建筑" : "\n双手握键长按 2 秒进入开发人员模式"));
            return;
        }

        Vector3 point;
        if (!TryGetSurfacePoint(out point)) return;
        if (phase == Phase.Origin)
        {
            pointA = point;
            ShowReference(ref referenceA, "A 点首次采样", pointA);
            phase = Phase.VerifyA;
            Show("A 已采集（黄球）\n再次瞄准同一实物 A 点，按扳机"); return;
        }
        if (phase == Phase.VerifyA)
        {
            repeatA = Vector3.Distance(pointA, point);
            phase = Phase.Direction;
            Show("A 重复差 " + Centimeters(repeatA) + " cm\n光点对准固定 B 点，按扳机"); return;
        }
        if (phase == Phase.Direction)
        {
            Vector3 direction = point - pointA;
            if (direction.magnitude < minimumSeparation) { Show("两点太近，请移动到 B 点重试"); return; }
            pointB = point;
            ShowReference(ref referenceB, "B 点首次采样", pointB);
            phase = Phase.VerifyB;
            Show("B 已采集（黄球）\n再次瞄准同一实物 B 点，按扳机"); return;
        }
        if (phase == Phase.VerifyB)
        {
            float repeatB = Vector3.Distance(pointB, point);
            float separation = Vector3.Distance(pointA, pointB);
            calibrationResult = "A/B 重复差 " + Centimeters(repeatA) + "/" + Centimeters(repeatB) + " cm\n"
                + "A-B 间距 " + separation.ToString("F2") + " m\n";
            if (separation < 1f) calibrationResult += "A-B 较近，远端方向误差可能放大\n";
            phase = Phase.CheckCChoose;
            Show(calibrationResult + "可选 C 点检查：瞄准远处固定点按扳机\n短按握键跳过"); return;
        }
        if (phase == Phase.CheckCChoose)
        {
            pointC = point;
            phase = Phase.CheckCRepeat;
            Show("再次瞄准同一 C 点，按扳机\n可从另一安全位置观察；短按握键跳过"); return;
        }
        if (phase == Phase.CheckCRepeat)
        {
            CompleteCalibration("C 点重复差 " + Centimeters(Vector3.Distance(pointC, point)) + " cm");
            return;
        }
        if (phase == Phase.Capture)
        {
            if (anchorBusy) { ShowCapture("正在保存位置，请稍候\n"); return; }
            string id = catalog.buildings[captureIndex].id;
            Vector3 local = sandboxRoot.InverseTransformPoint(point);
            if (IsCustom(id))
            { if (!SaveCustomPosition(id, local)) return; }
            else if (!SavePoint(id, local)) return;
            PlaceMarker(captureIndex);
            movingSelectedBuilding = false;
            phase = Phase.Explore;
            OpenBuildingPanel();
            buildingPanel.ShowList("建筑位置已保存");
        }
    }

    private void CompleteCalibration(string checkResult)
    {
        ClearReferences();
        calibrationChanged = true;
        Vector3 direction = pointB - pointA;
        float yaw = Mathf.Atan2(-direction.z, direction.x) * Mathf.Rad2Deg;
        sandboxRoot.SetPositionAndRotation(pointA, Quaternion.Euler(0, yaw, 0));
        RestoreMarkers();
        string result = calibrationResult + checkResult + "；重复差不代表绝对精度\n";
        if (RecordedCount() > 0 || saveBlocked || unknownSavedIds)
        { phase = Phase.Explore; ShowExplore(result + (saveBlocked ? "存档异常，已阻止保存" : unknownSavedIds ? "旧建筑编号不匹配，已阻止保存" : "已恢复建筑标记")); }
        else { phase = Phase.Explore; ShowExplore(result + "标定完成，可新增建筑或采集预设建筑"); }
        SaveAnchor();
    }

    private void RestartCalibration()
    {
        anchorGeneration++; anchorHandle = 0; anchorLost = false; visitorMode = false; anchorSaveQueued = false;
        ClearReferences();
        movingSelectedBuilding = false; selectedBuildingId = null;
        phase = Phase.Height;
        foreach (var marker in markers.Values) if (marker) marker.gameObject.SetActive(false);
        Show("重新设置参考高度\n小球中心对准 A、B 同高的参考面，按扳机");
    }

    private void ShowReference(ref GameObject marker, string markerName, Vector3 position)
    {
        if (!marker)
        {
            marker = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            marker.name = markerName;
            marker.transform.localScale = Vector3.one * 0.025f;
            var collider = marker.GetComponent<Collider>();
            collider.enabled = false;
            if (Application.isPlaying) Destroy(collider); else DestroyImmediate(collider);
            if (!referenceMaterial)
            {
                referenceMaterial = new Material(marker.GetComponent<Renderer>().sharedMaterial);
                referenceMaterial.color = Color.yellow;
            }
            marker.GetComponent<Renderer>().sharedMaterial = referenceMaterial;
        }
        marker.transform.position = position;
        marker.SetActive(true);
    }

    private void ClearReferences()
    {
        if (referenceA) referenceA.SetActive(false);
        if (referenceB) referenceB.SetActive(false);
    }

    private static string Centimeters(float meters) { return (meters * 100f).ToString("F1"); }

    private void UpdateDiagnostics()
    {
        bool surfaceMode = phase == Phase.Origin || phase == Phase.Direction ||
                           phase == Phase.VerifyA || phase == Phase.VerifyB || phase == Phase.CheckCChoose || phase == Phase.CheckCRepeat || phase == Phase.Capture;
        if (!surfaceMode) return;
        Vector3 point;
        if (!TryGetSurfacePoint(out point))
        { SetText(status + "\n射线无有效落点：向下指向参考面（0.1–10 m）"); return; }
        float distance = Vector3.Distance(rightController.transform.position, point);
        float angle = Mathf.Asin(Mathf.Clamp(-rightController.transform.forward.y, 0f, 1f)) * Mathf.Rad2Deg;
        string warning = angle < 15f ? " 角度浅，误差易放大" : "";
        SetText(status + "\n距离 " + distance.ToString("F1") + " m，向下 " + angle.ToString("F0") + "°" + warning);
    }

    private int FirstMissing()
    {
        for (int i = 0; i < catalog.buildings.Count; i++)
        { Vector3 position; if (!TryGetPosition(catalog.buildings[i].id, out position)) return i; }
        return -1;
    }

    private int RecordedCount()
    {
        int count = 0;
        foreach (var building in catalog.buildings)
        { Vector3 position; if (TryGetPosition(building.id, out position)) count++; }
        return count;
    }

    private void ShowCapture(string prefix = "")
    {
        Vector3 position;
        bool exists = TryGetPosition(catalog.buildings[captureIndex].id, out position);
        Show(prefix + "采集 " + (captureIndex + 1) + "/" + catalog.buildings.Count + "：" + catalog.buildings[captureIndex].displayName +
             (exists ? "（重记）" : "") + "\n右手射线对准参考面上的建筑位置，按扳机保存\n点击旁边“取消移动 / 返回”可取消；确认前旧位置保留" + (unknownSavedIds ? "\n旧建筑编号不匹配，保存已停用" : ""));
    }

    private void ShowExplore(string message)
    {
        if (buildingPanel && buildingPanel.IsOpen) buildingPanel.Resume(message);
        Show(message + "\n已记录 " + RecordedCount() + "/" + catalog.buildings.Count + " 栋" +
             (CanManageBuildings ? "\n点击提示框旁的“建筑管理”管理图标\n双手握键长按进入开发人员菜单" : "\n右手指向建筑并按扳机查看\n双手握键长按 2 秒进入开发人员模式") +
             (unknownSavedIds ? "\n旧建筑编号不匹配，旧点位保存停用" : ""));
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
                if (catalog && catalog.buildings != null)
                    foreach (var saved in data.points)
                        if (!catalog.buildings.Exists(b => b != null && b.id == saved.id)) unknownSavedIds = true;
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
        if (saveBlocked || unknownSavedIds) { Show("存档异常或建筑编号不匹配，已阻止保存"); return false; }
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

    private async Task<bool> StartAnchorProvider()
    {
        anchorProviderFailure = null;
        if (Application.platform != RuntimePlatform.Android) return false;
        PxrSenseDataProviderState state;
        var check = PXR_MixedReality.GetSenseDataProviderState(PxrSenseDataProviderType.SpatialAnchor, out state);
        // XR can still be initializing on the first scene frame. Wait for its handle
        // before starting; keep the SDK start call so it can request MR permission.
        for (int attempt = 0; check != PxrResult.SUCCESS && attempt < 25; attempt++)
        {
            await Task.Delay(200);
            if (!this) return false;
            check = PXR_MixedReality.GetSenseDataProviderState(PxrSenseDataProviderType.SpatialAnchor, out state);
        }
        if (check == PxrResult.SUCCESS && state == PxrSenseDataProviderState.Running) return true;
        var start = PXR_MixedReality.StartSenseDataProvider(PxrSenseDataProviderType.SpatialAnchor);
        if (await Task.WhenAny(start, Task.Delay(15000)) != start)
        { anchorProviderFailure = "空间定位服务启动超时，请检查空间数据权限"; return false; }
        var result = await start;
        if (result == PxrResult.SUCCESS) return true;
        anchorProviderFailure = "空间定位服务启动失败：" + result + " (" + (int)result + ")";
        return false;
    }

    private async void TryRestoreAnchor()
    {
        if (anchorBusy) { Show("空间定位仍在处理，请稍后重试"); return; }
        if (Application.platform != RuntimePlatform.Android)
        {
            phase = Phase.Height;
            Show("编辑器无法恢复头显空间锚点\n真机首次设置时，将小球中心对准参考高度并按扳机");
            return;
        }
        if (PlayerPrefs.GetInt(FramePendingKey, 0) != 0)
        { ShowAnchorRestoreFailure("上次重新标定未完成保存，为避免位置错配未加载旧锚点"); return; }
        if (!PlayerPrefs.HasKey(AnchorKey))
        {
            phase = Phase.Height;
            Show(PlayerPrefs.HasKey(OldAnchorKey)
                ? "旧版定位需重新标定；工作人员请设置参考高度"
                : "未找到已保存的沙盘位置，请工作人员设置参考高度\n已记录建筑 " + RecordedCount() + " 栋");
            return;
        }
        Guid id;
        if (!Guid.TryParse(PlayerPrefs.GetString(AnchorKey), out id) || id == Guid.Empty)
        { ShowAnchorRestoreFailure("已保存的锚点编号格式异常；原数据已保留"); return; }
        phase = Phase.RestoringAnchor;
        int generation = ++anchorGeneration;
        anchorBusy = true;
        HideRay();
        Show("正在恢复沙盘位置，请在沙盘附近观察周围环境\n扳机不会重新标定；如需替换定位，请进入开发人员菜单确认");
        try
        {
            if (!await StartAnchorProvider()) throw new Exception(anchorProviderFailure ?? "空间定位服务或权限不可用");
            if (generation != anchorGeneration) return;
            var query = PXR_MixedReality.QuerySpatialAnchorAsync(new[] { id });
            if (await Task.WhenAny(query, Task.Delay(15000)) != query) throw new Exception("查找锚点超时");
            var result = await query;
            if (generation != anchorGeneration) return;
            if (result.result != PxrResult.SUCCESS)
                throw new Exception("查询锚点失败：" + result.result + " (" + (int)result.result + ")");
            if (result.anchorHandleList == null || result.anchorHandleList.Count == 0)
                throw new Exception("系统未返回已保存的锚点；请确认处于原房间，且未卸载应用或清除空间数据");
            ulong handle = result.anchorHandleList[0];
            Guid found;
            if (PXR_MixedReality.GetAnchorUuid(handle, out found) != PxrResult.SUCCESS || found != id) throw new Exception("锚点编号不匹配");
            Vector3 position = Vector3.zero; Quaternion rotation = Quaternion.identity;
            bool located = false;
            for (int attempt = 0; attempt < 80 && generation == anchorGeneration; attempt++)
            {
                if (TryLocateAnchorWorld(handle, out position, out rotation)) { located = true; break; }
                await Task.Delay(250);
            }
            if (generation != anchorGeneration) return;
            if (!located) throw new Exception("锚点存在但定位超时：" + anchorLocateFailure + "；请观察周围环境后重试");
            anchorHandle = handle;
            sandboxRoot.SetPositionAndRotation(position, rotation);
            planeHeight = position.y;
            RestoreMarkers();
            calibrationChanged = false; visitorMode = !developerMode; visitorCardOpen = false; phase = Phase.Explore;
            ShowExplore(RecordedCount() == 0
                ? "沙盘位置已恢复，但没有可显示的建筑点位"
                : "沙盘位置已恢复，请先检查虚实对齐");
        }
        catch (Exception e)
        {
            Debug.LogWarning("Sandbox anchor restore: " + e.Message);
            if (generation == anchorGeneration) ShowAnchorRestoreFailure(e.Message);
        }
        finally
        {
            anchorBusy = false;
            if (anchorSaveQueued && calibrationChanged && phase == Phase.Explore)
            { anchorSaveQueued = false; SaveAnchor(); }
        }
    }

    private void ShowAnchorRestoreFailure(string reason)
    {
        phase = Phase.RestoreFailed;
        HideRay();
        Show("沙盘位置未恢复\n原因：" + reason + "\n双手握键长按 2 秒进入开发人员菜单，可重试恢复或确认重新标定");
        Debug.LogWarning("GBU MR anchor recovery: " + reason);
    }

    private async void SaveAnchor()
    {
        if (Application.platform != RuntimePlatform.Android) { ShowExplore("编辑器无法保存空间锚点，请在头显验证"); return; }
        if (anchorBusy)
        {
            anchorSaveQueued = true;
            ShowExplore("空间定位处理中，完成后自动保存沙盘位置");
            return;
        }
        anchorSaveQueued = false;
        int generation = ++anchorGeneration;
        anchorBusy = true;
        ShowExplore("正在保存沙盘位置，请保持应用运行");
        try
        {
            if (!await StartAnchorProvider()) throw new Exception(anchorProviderFailure ?? "空间定位服务或权限不可用");
            if (generation != anchorGeneration) return;
            Transform trackingOrigin = rightController.transform.parent;
            if (!trackingOrigin) throw new Exception("缺少追踪坐标参考对象");
            Vector3 trackingPosition = trackingOrigin.InverseTransformPoint(sandboxRoot.position);
            Quaternion trackingRotation = Quaternion.Inverse(trackingOrigin.rotation) * sandboxRoot.rotation;
            var create = PXR_MixedReality.CreateSpatialAnchorAsync(trackingPosition, trackingRotation);
            if (await Task.WhenAny(create, Task.Delay(15000)) != create) throw new Exception("创建锚点超时");
            var created = await create;
            if (created.result != PxrResult.SUCCESS || created.uuid == Guid.Empty)
                throw new Exception("创建锚点失败：" + created.result + " (" + (int)created.result + ")");
            if (generation != anchorGeneration) { PXR_MixedReality.DestroyAnchor(created.anchorHandle); return; }
            var persist = PXR_MixedReality.PersistSpatialAnchorAsync(created.anchorHandle);
            if (await Task.WhenAny(persist, Task.Delay(15000)) != persist) throw new Exception("保存锚点超时");
            var persistResult = await persist;
            if (persistResult != PxrResult.SUCCESS)
                throw new Exception("保存锚点失败：" + persistResult + " (" + (int)persistResult + ")");
            if (generation != anchorGeneration) return;
            // Verify the new anchor can be located before replacing the old reference.
            Vector3 locatedPosition = Vector3.zero; Quaternion locatedRotation = Quaternion.identity;
            bool located = false;
            for (int attempt = 0; attempt < 40 && generation == anchorGeneration; attempt++)
            {
                if (TryLocateAnchorWorld(created.anchorHandle, out locatedPosition, out locatedRotation)) { located = true; break; }
                await Task.Delay(250);
            }
            if (generation != anchorGeneration) return;
            if (!located) throw new Exception("锚点已创建但无法定位，请重新尝试保存");
            // Reject a clearly inconsistent initial pose before committing the new frame.
            if (Vector3.Distance(locatedPosition, sandboxRoot.position) > 0.10f ||
                Quaternion.Angle(locatedRotation, sandboxRoot.rotation) > 5f)
                throw new Exception("锚点初始定位偏差过大，请检查环境并重新保存");
            PlayerPrefs.SetString(AnchorKey, created.uuid.ToString());
            PlayerPrefs.SetInt(FramePendingKey, 0);
            PlayerPrefs.Save();
            anchorHandle = created.anchorHandle; calibrationChanged = false;
            ShowExplore("沙盘位置已保存；重启后需检查对齐");
        }
        catch (Exception e)
        {
            Debug.LogWarning("Sandbox anchor save: " + e.Message);
            if (generation == anchorGeneration) ShowExplore("位置未保存；下次需手动标定\n进入工作人员菜单，按左手 X 重试\n" + e.Message);
        }
        finally
        {
            anchorBusy = false;
            if (anchorSaveQueued && calibrationChanged && phase == Phase.Explore)
            { anchorSaveQueued = false; SaveAnchor(); }
        }
    }

    private bool TryLocateAnchorWorld(ulong handle, out Vector3 position, out Quaternion rotation)
    {
        position = Vector3.zero; rotation = Quaternion.identity;
        if (!rightController || !rightController.transform.parent)
        { anchorLocateFailure = "追踪坐标参考尚未就绪"; return false; }
        Vector3 trackingPosition; Quaternion trackingRotation;
        var result = PXR_MixedReality.LocateAnchor(handle, out trackingPosition, out trackingRotation);
        if (result != PxrResult.SUCCESS)
        { anchorLocateFailure = result + " (" + (int)result + ")"; return false; }
        if (!CampusPointData.IsFinite(trackingPosition))
        { anchorLocateFailure = "返回的位置无效"; return false; }
        float magnitude = trackingRotation.x * trackingRotation.x + trackingRotation.y * trackingRotation.y +
                          trackingRotation.z * trackingRotation.z + trackingRotation.w * trackingRotation.w;
        if (float.IsNaN(magnitude) || float.IsInfinity(magnitude) || magnitude < 0.0001f)
        { anchorLocateFailure = "返回的朝向无效"; return false; }
        var trackingOrigin = rightController.transform.parent;
        position = trackingOrigin.TransformPoint(trackingPosition);
        rotation = trackingOrigin.rotation * trackingRotation;
        anchorLocateFailure = null;
        return true;
    }

    private bool UpdateAnchorPose()
    {
        Vector3 position; Quaternion rotation;
        if (!TryLocateAnchorWorld(anchorHandle, out position, out rotation))
        {
            if (!anchorLost)
            {
                anchorLost = true;
                if (buildingPanel && buildingPanel.IsOpen) CloseBuildingPanel();
                foreach (var marker in markers.Values) if (marker) marker.gameObject.SetActive(false);
                HideRay(); SetText("空间定位丢失，请联系工作人员\n长按右手握键两秒可手动重标定");
            }
            return false;
        }
        sandboxRoot.SetPositionAndRotation(position, rotation);
        planeHeight = position.y;
        if (anchorLost) { anchorLost = false; RestoreMarkers(); ShowExplore("定位已恢复，请检查虚实对齐"); }
        return true;
    }

    private CustomBuilding FindCustom(string id)
    { return custom.buildings.Find(b => b.id == id); }

    private bool IsCustom(string id)
    { var entry = FindCustom(id); return entry != null && entry.isCustom; }

    private bool TryGetPosition(string id, out Vector3 position)
    {
        if (custom.deletedIds.Contains(id)) { position = Vector3.zero; return false; }
        var entry = FindCustom(id);
        if (entry != null && entry.isCustom && entry.hasPosition)
        { position = entry.position; return true; }
        if (entry != null && entry.isCustom) { position = Vector3.zero; return false; }
        return data.TryGet(id, out position);
    }

    private void LoadCustomBuildings()
    {
        if (!catalog || !PlayerPrefs.HasKey(CustomKey)) return;
        try
        {
            string json = PlayerPrefs.GetString(CustomKey);
            if (string.IsNullOrWhiteSpace(json) || !json.Contains("\"version\"") || !json.Contains("\"buildings\"")) throw new Exception("missing fields");
            var loaded = JsonUtility.FromJson<CustomData>(json);
            if (loaded == null || loaded.version != 1 || loaded.buildings == null) throw new Exception("invalid custom data");
            // Existing v1 saves have neither of these new fields.
            if (loaded.deletedIds == null) loaded.deletedIds = new List<string>();
            var deleted = new HashSet<string>();
            foreach (string id in loaded.deletedIds)
                if (string.IsNullOrWhiteSpace(id) || !deleted.Add(id)) throw new Exception("invalid deleted building IDs");
            var ids = new HashSet<string>();
            foreach (var entry in loaded.buildings)
            {
                if (entry == null || string.IsNullOrWhiteSpace(entry.id) || string.IsNullOrWhiteSpace(entry.name) ||
                    !ids.Add(entry.id) || (entry.hasPosition && !CampusPointData.IsFinite(entry.position))) throw new Exception("invalid building");
                var existing = catalog.buildings.Find(b => b.id == entry.id);
                if (entry.isCustom && existing != null) throw new Exception("duplicate building ID");
            }
            foreach (var entry in loaded.buildings)
            {
                var existing = catalog.buildings.Find(b => b.id == entry.id);
                if (entry.isCustom)
                    catalog.buildings.Add(new CampusBuildingCatalog.Building { id = entry.id, displayName = entry.name, description = "", labelHeight = 0.15f });
                else if (existing != null) existing.displayName = entry.name;
                var target = catalog.buildings.Find(b => b.id == entry.id);
                if (target != null && entry.hasDescription) target.description = entry.description ?? "";
            }
            custom = loaded;
            ApplyDeletedBuildings();
        }
        catch (Exception e) { customSaveBlocked = true; Debug.LogError("Custom building data retained; editing disabled: " + e.Message); }
    }

    private bool SaveCustomData(CustomData candidate)
    {
        if (customSaveBlocked) { Show("自定义建筑数据异常，已阻止保存"); return false; }
        try
        {
            PlayerPrefs.SetString(CustomKey, JsonUtility.ToJson(candidate));
            PlayerPrefs.Save(); custom = candidate; return true;
        }
        catch (Exception e) { Debug.LogError("Custom building save failed: " + e.Message); Show("保存失败，请重试"); return false; }
    }

    private bool SaveCustomPosition(string id, Vector3 position)
    {
        if (!CampusPointData.IsFinite(position)) return false;
        var candidate = JsonUtility.FromJson<CustomData>(JsonUtility.ToJson(custom));
        var entry = candidate.buildings.Find(b => b.id == id && b.isCustom);
        if (entry == null) return false;
        entry.position = position; entry.hasPosition = true;
        return SaveCustomData(candidate);
    }

    private void ApplyDeletedBuildings()
    {
        var deleted = new HashSet<string>(custom.deletedIds);
        catalog.buildings.RemoveAll(building => deleted.Contains(building.id));
        data.points.RemoveAll(point => deleted.Contains(point.id));
        foreach (string id in deleted)
        {
            CampusBuildingMarker marker;
            if (markers.TryGetValue(id, out marker) && marker)
            {
                marker.gameObject.SetActive(false);
                if (Application.isPlaying) Destroy(marker.gameObject);
                else DestroyImmediate(marker.gameObject);
            }
            markers.Remove(id);
        }
    }

    private void CleanupUncalibratedBuildings()
    {
        // One migration only. Later, deliberately added but not yet positioned rows
        // remain available for positioning or explicit deletion by the developer.
        if (custom.uncalibratedEntriesCleaned || customSaveBlocked || saveBlocked || !catalog) return;
        var obsolete = new HashSet<string>();
        foreach (var building in catalog.buildings)
        {
            Vector3 position;
            if (!TryGetPosition(building.id, out position)) obsolete.Add(building.id);
        }
        var candidate = JsonUtility.FromJson<CustomData>(JsonUtility.ToJson(custom));
        candidate.uncalibratedEntriesCleaned = true;
        foreach (string id in obsolete)
            if (!candidate.deletedIds.Contains(id)) candidate.deletedIds.Add(id);
        candidate.buildings.RemoveAll(building => obsolete.Contains(building.id));
        if (!SaveCustomData(candidate)) return;
        ApplyDeletedBuildings();
        cleanedUncalibratedCount = obsolete.Count;
        if (obsolete.Count > 0) Debug.Log("GBU MR: Removed " + obsolete.Count + " obsolete uncalibrated building records.");
    }

    private void BeginNameEdit(string id, bool isNew, bool description = false)
    {
        if (!CanManageBuildings) return;
        if (customSaveBlocked) { buildingPanel.Resume("自定义建筑数据异常，已阻止编辑"); return; }
        var selected = isNew ? null : catalog.buildings.Find(b => b.id == id);
        if (!isNew && selected == null) { buildingPanel.ShowList("建筑不存在，请重新选择"); return; }
        string initial = isNew ? "" : (description ? selected.description : selected.displayName) ?? "";
        editingId = id; editingNew = isNew; editingDescription = description;
        nameKeyboard = TouchScreenKeyboard.Open(initial, TouchScreenKeyboardType.Default, false, description, false, false, description ? "建筑介绍" : "建筑名称", description ? 256 : 32);
        if (nameKeyboard == null)
        { buildingPanel.Resume("无法打开系统键盘，请检查头显输入支持"); return; }
        buildingPanel.ShowInputCancel();
        HideRay();
        Show((description ? "输入建筑介绍并确认" : "输入建筑名称并确认") + "\n点击“取消输入”或按右手 B 返回");
    }

    private void UpdateNameKeyboard()
    {
        var left = InputDevices.GetDeviceAtXRNode(XRNode.LeftHand);
        var right = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
        bool wasRightTriggerDown = lastTrigger;
        bool wasLeftTriggerDown = lastLeftTrigger;
        bool wasCancelDown = lastRename;
        TryReadButton(rightController.activateAction.action, right, UnityEngine.XR.CommonUsages.triggerButton, out lastTrigger);
        TryReadButton(rightController.selectAction.action, right, UnityEngine.XR.CommonUsages.gripButton, out lastGrip);
        right.TryGetFeatureValue(UnityEngine.XR.CommonUsages.primaryButton, out lastAdd);
        right.TryGetFeatureValue(UnityEngine.XR.CommonUsages.secondaryButton, out lastRename);
        left.TryGetFeatureValue(UnityEngine.XR.CommonUsages.primaryButton, out lastVisitor);
        left.TryGetFeatureValue(UnityEngine.XR.CommonUsages.triggerButton, out lastLeftTrigger);
        holdHandled = true;

        if ((lastRename && !wasCancelDown) || Keyboard.current?.escapeKey.wasPressedThisFrame == true)
        {
            CancelNameEdit();
            return;
        }

        var keyboardStatus = nameKeyboard.status;
        if (keyboardStatus != TouchScreenKeyboard.Status.Visible)
        {
            FinishNameEdit(keyboardStatus == TouchScreenKeyboard.Status.Done ? nameKeyboard.text ?? "" : null);
            return;
        }

        bool rightAvailable = UpdateRightHandPose(right);
        bool leftAvailable = TryGetLeftRay(left, out Ray leftRay);
        buildingPanel.ProcessPointers(
            new Ray(rightController.transform.position, rightController.transform.forward), lastTrigger && !wasRightTriggerDown,
            leftAvailable, leftRay, lastLeftTrigger && !wasLeftTriggerDown, rightAvailable);
    }

    private void CancelNameEdit()
    {
        if (nameKeyboard != null) nameKeyboard.active = false;
        FinishNameEdit(null);
    }

    private void FinishNameEdit(string submittedText)
    {
        nameKeyboard = null;
        phase = Phase.ManagementPanel;
        if (submittedText == null) { buildingPanel.Resume("已取消输入"); return; }

        string text = submittedText.Trim();
        if (text.Length == 0) { buildingPanel.Resume("输入为空，未保存"); return; }
        var building = editingNew ? null : catalog.buildings.Find(b => b.id == editingId);
        if (!editingNew && building == null) { buildingPanel.ShowList("建筑不存在，请重新选择"); return; }
        if (building != null && text == (editingDescription ? building.description : building.displayName)?.Trim())
        { buildingPanel.Resume("内容未修改"); return; }

        var candidate = JsonUtility.FromJson<CustomData>(JsonUtility.ToJson(custom));
        string id = editingNew ? "custom-" + Guid.NewGuid().ToString("N") : editingId;
        var entry = candidate.buildings.Find(b => b.id == id);
        if (entry == null) { entry = new CustomBuilding { id = id, isCustom = editingNew }; candidate.buildings.Add(entry); }
        if (editingDescription) { entry.name = building.displayName; entry.description = text; entry.hasDescription = true; }
        else entry.name = text;
        if (!SaveCustomData(candidate)) { buildingPanel.Resume("保存失败，原资料已保留，请重试"); return; }

        if (building == null) { building = new CampusBuildingCatalog.Building { id = id, labelHeight = 0.15f, description = "" }; catalog.buildings.Add(building); }
        if (editingDescription) building.description = text; else building.displayName = text;
        if (!editingDescription && markers.TryGetValue(id, out CampusBuildingMarker marker) && marker) marker.SetName(text);
        if (editingNew)
        {
            selectedBuildingId = id;
            captureIndex = catalog.buildings.Count - 1;
            movingSelectedBuilding = true;
            phase = Phase.Capture;
            buildingPanel.Suspend();
            ShowCapture("已新增名称，请采集位置\n");
        }
        else buildingPanel.Resume(editingDescription ? "建筑介绍已保存" : "建筑名称已保存");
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
        if (!TryGetPosition(building.id, out local)) return;
        CampusBuildingMarker marker;
        if (!markers.TryGetValue(building.id, out marker) || !marker)
        {
            var go = new GameObject("Building_" + building.id);
            go.transform.SetParent(sandboxRoot, false);
            marker = go.AddComponent<CampusBuildingMarker>();
            marker.Initialize(building, instructions.font, buildingMarkerSprite,
                buildingMarkerHoverSprite, buildingMarkerStemSprite);
            markers[building.id] = marker;
        }
        marker.transform.localPosition = local + Vector3.up * building.labelHeight;
        marker.gameObject.SetActive(true);
    }

    private void ShowStaffMenu(string prefix = "")
    {
        if (!CanManageBuildings) { Show(prefix + "双手握键长按 2 秒进入开发人员模式"); return; }
        string location = anchorBusy ? "正在保存定位" : anchorHandle != 0 ? "定位已就绪" : calibrationChanged ? "定位未保存" : "定位未恢复";
        Show(prefix + "开发人员管理 · " + location + "\n点击提示框旁的“建筑管理”管理建筑\n右手扳机：重试恢复已保存位置\n左手扳机：重新标定\n左手 X：进入访客模式");
    }

    private bool CanManageBuildings => developerMode && !visitorMode;

    private void RefreshBuildingPanelVisibility()
    {
        if (buildingPanel) buildingPanel.SetStaffVisible(CanManageBuildings, phase == Phase.Capture && movingSelectedBuilding);
    }

    private void ExitDeveloperMode()
    {
        developerMode = false;
        visitorMode = true;
        RefreshBuildingPanelVisibility();
    }

    private bool HasBuildingFrame => anchorHandle != 0 || calibrationChanged;

    private void InitializeBuildingPanel()
    {
        buildingPanel = gameObject.AddComponent<BuildingManagementPanel>();
        buildingPanel.Initialize(instructions, laserMaterial);
        buildingPanel.GetItems = GetManagementItems;
        buildingPanel.CanAdd = () => CanManageBuildings && HasBuildingFrame && !anchorBusy && !customSaveBlocked;
        buildingPanel.OpenRequested = OpenBuildingPanel;
        buildingPanel.CloseRequested = CloseBuildingPanel;
        buildingPanel.CancelInputRequested = CancelNameEdit;
        buildingPanel.MoveRequested = BeginPanelMove;
        buildingPanel.AddRequested = () => BeginNameEdit(null, true);
        buildingPanel.RenameRequested = id => { selectedBuildingId = id; BeginNameEdit(id, false); };
        buildingPanel.DescriptionRequested = id => { selectedBuildingId = id; BeginNameEdit(id, false, true); };
        buildingPanel.DeleteRequested = id => { selectedBuildingId = id; DeleteSelectedMarker(); };
    }

    private List<BuildingManagementPanel.Item> GetManagementItems()
    {
        var items = new List<BuildingManagementPanel.Item>();
        foreach (var building in catalog.buildings)
        {
            Vector3 position;
            bool exists = TryGetPosition(building.id, out position);
            bool writable = IsCustom(building.id) ? !customSaveBlocked : !saveBlocked && !unknownSavedIds;
            items.Add(new BuildingManagementPanel.Item {
                id = building.id, name = building.displayName, description = building.description,
                hasPosition = exists, canMove = CanManageBuildings && HasBuildingFrame && !anchorBusy && writable,
                canEdit = CanManageBuildings && !customSaveBlocked,
                canDelete = CanManageBuildings && !customSaveBlocked && !anchorBusy
            });
        }
        return items;
    }

    private void OpenBuildingPanel()
    {
        if (!CanManageBuildings || nameKeyboard != null) return;
        if (phase == Phase.Capture && movingSelectedBuilding)
        {
            movingSelectedBuilding = false;
            phase = Phase.Explore;
            ShowExplore("已取消移动，原位置保留");
        }
        phaseBeforePanel = phase;
        statusBeforePanel = status;
        phase = Phase.ManagementPanel;
        buildingPanel.Open();
        if (cleanedUncalibratedCount > 0)
        {
            buildingPanel.ShowList("已清理 " + cleanedUncalibratedCount + " 条旧的未标定建筑记录");
            cleanedUncalibratedCount = 0;
        }
        HideRay();
    }

    private void CloseBuildingPanel()
    {
        buildingPanel.Close();
        selectedBuildingId = null;
        phase = phaseBeforePanel;
        if (phase == Phase.StaffMenu) ShowStaffMenu();
        else if (phase == Phase.Explore) ShowExplore("建筑管理已关闭");
        else Show(statusBeforePanel);
    }

    private void BeginPanelMove(string id)
    {
        if (!CanManageBuildings) return;
        var item = GetManagementItems().Find(b => b.id == id);
        if (item == null || !item.canMove) { buildingPanel.Resume("请先完成沙盘定位，并确认该建筑存档可保存"); return; }
        selectedBuildingId = id;
        captureIndex = catalog.buildings.FindIndex(b => b.id == id);
        movingSelectedBuilding = true;
        phase = Phase.Capture;
        buildingPanel.Suspend();
        HideRay();
        ShowCapture("移动建筑：" + item.name + "\n");
    }

    private void ShowManagementError(string message)
    { buildingPanel.Resume(message.Trim()); }

    private void DeleteSelectedMarker()
    {
        if (!CanManageBuildings || phase != Phase.ManagementPanel) return;
        if (anchorBusy) { ShowManagementError("正在保存定位，请稍候再删除"); return; }
        if (customSaveBlocked) { ShowManagementError("建筑存档异常，删除已停用"); return; }
        string id = selectedBuildingId;
        if (!catalog.buildings.Exists(building => building.id == id))
        { buildingPanel.ShowList("建筑不存在，请重新选择"); return; }

        // The persisted deletion registry is authoritative for both built-in and
        // custom buildings. One write removes the record even if it has no point.
        // Original position files need not be overwritten to prevent resurrection.
        var candidate = JsonUtility.FromJson<CustomData>(JsonUtility.ToJson(custom));
        if (!candidate.deletedIds.Contains(id)) candidate.deletedIds.Add(id);
        candidate.buildings.RemoveAll(building => building.id == id);
        if (!SaveCustomData(candidate))
        { ShowManagementError("删除未保存，原建筑已保留，请检查设备存储后重试"); return; }
        ApplyDeletedBuildings();
        selectedBuildingId = null;
        movingSelectedBuilding = false;
        visitorCardOpen = false;
        captureIndex = Mathf.Clamp(captureIndex, 0, Mathf.Max(0, catalog.buildings.Count - 1));
        phase = Phase.ManagementPanel;
        buildingPanel.ShowList("建筑记录和图标已删除，需要时可点击“新增建筑”重新添加");
    }

    private bool TryGetLeftRay(UnityEngine.XR.InputDevice device, out Ray ray)
    {
        ray = default(Ray);
        bool tracked;
        Vector3 position; Quaternion rotation;
        if (!device.isValid || !rightController.transform.parent ||
            (device.TryGetFeatureValue(UnityEngine.XR.CommonUsages.isTracked, out tracked) && !tracked) ||
            !device.TryGetFeatureValue(UnityEngine.XR.CommonUsages.devicePosition, out position) ||
            !device.TryGetFeatureValue(UnityEngine.XR.CommonUsages.deviceRotation, out rotation) ||
            !CampusPointData.IsFinite(position)) return false;
        float length = rotation.x * rotation.x + rotation.y * rotation.y + rotation.z * rotation.z + rotation.w * rotation.w;
        if (float.IsNaN(length) || float.IsInfinity(length) || length < 0.0001f) return false;
        var origin = rightController.transform.parent;
        ray = new Ray(origin.TransformPoint(position), origin.rotation * rotation * Vector3.forward);
        return true;
    }

    private CampusBuildingMarker FindHit(out float distance)
    { return FindHit(new Ray(rightController.transform.position, rightController.transform.forward), out distance); }

    private CampusBuildingMarker FindHit(Ray ray, out float distance)
    {
        distance = 10f;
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
        bool surfaceMode = phase == Phase.Origin || phase == Phase.Direction || phase == Phase.VerifyA || phase == Phase.VerifyB || phase == Phase.CheckCChoose || phase == Phase.CheckCRepeat || phase == Phase.Capture;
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

    private void HideRay(bool includeManagement = true)
    {
        if (includeManagement && buildingPanel) buildingPanel.HidePointers();
        if (rayLine) rayLine.enabled = false;
        if (rayTarget) rayTarget.SetActive(false);
        if (pointerTip)
        {
            var pointerRenderer = pointerTip.GetComponent<Renderer>();
            if (pointerRenderer) pointerRenderer.enabled = false;
        }
    }

    private void Show(string message) { status = message; SetText(message); }
    private void SetText(string message) { if (instructions) instructions.text = message; }

    private void OnDestroy()
    {
        if (nameKeyboard != null) nameKeyboard.active = false;
        if (referenceA) { if (Application.isPlaying) Destroy(referenceA); else DestroyImmediate(referenceA); }
        if (referenceB) { if (Application.isPlaying) Destroy(referenceB); else DestroyImmediate(referenceB); }
        if (referenceMaterial) { if (Application.isPlaying) Destroy(referenceMaterial); else DestroyImmediate(referenceMaterial); }
        if (rayTarget) { if (Application.isPlaying) Destroy(rayTarget); else DestroyImmediate(rayTarget); }
        if (rayLine) { if (Application.isPlaying) Destroy(rayLine.gameObject); else DestroyImmediate(rayLine.gameObject); }
        if (catalog) { if (Application.isPlaying) Destroy(catalog); else DestroyImmediate(catalog); }
        if (targetMaterial) { if (Application.isPlaying) Destroy(targetMaterial); else DestroyImmediate(targetMaterial); }
    }
}
