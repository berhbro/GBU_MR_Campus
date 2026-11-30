using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.XR.Management;
using UnityEngine;

// Fail before packaging if SDK changes have cleared the Android XR loader list.
public class CampusBuildCheck : IPreprocessBuildWithReport
{
    public int callbackOrder => -100;

    public void OnPreprocessBuild(BuildReport report)
    {
        if (report.summary.platform == BuildTarget.Android) RequirePicoLoader();
    }

    [MenuItem("GBU MR/Check Android XR Setup")]
    public static void CheckSetup()
    {
        RequirePicoLoader();
        Debug.Log("GBU MR: PICO Android XR loader and automatic initialization are configured.");
    }

    private static void RequirePicoLoader()
    {
        var settings = XRGeneralSettingsPerBuildTarget.XRGeneralSettingsForBuildTarget(BuildTargetGroup.Android);
        if (settings != null && settings.InitManagerOnStart && settings.Manager != null)
            foreach (var loader in settings.Manager.activeLoaders)
                if (loader != null && loader.GetType().FullName == "Unity.XR.PXR.PXR_Loader") return;

        throw new BuildFailedException("GBU MR: Enable PICO and Initialize XR on Startup in Project Settings > XR Plug-in Management > Android before building.");
    }
}
