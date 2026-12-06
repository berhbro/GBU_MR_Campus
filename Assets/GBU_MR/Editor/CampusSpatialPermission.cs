using System;
using System.IO;
using System.Xml;
using UnityEditor.Android;
using UnityEngine;

// PICO SDK 3.4 does not declare SPATIAL_DATA when only spatial anchors are enabled.
// Patch the generated Unity library manifest without replacing Unity's main manifest.
public sealed class CampusSpatialPermission : IPostGenerateGradleAndroidProject
{
    public int callbackOrder => 1000;
    private const string AndroidNamespace = "http://schemas.android.com/apk/res/android";
    private const string PermissionName = "com.picovr.permission.SPATIAL_DATA";

    public void OnPostGenerateGradleAndroidProject(string path)
    {
        string manifestPath = Path.Combine(path, "src", "main", "AndroidManifest.xml");
        var doc = new XmlDocument();
        doc.Load(manifestPath);
        var root = doc.DocumentElement;
        if (root == null || root.Name != "manifest") throw new InvalidOperationException("Android manifest root missing");
        foreach (XmlNode node in root.SelectNodes("uses-permission"))
            if (node.Attributes?["name", AndroidNamespace]?.Value == PermissionName) return;
        var permission = doc.CreateElement("uses-permission");
        var name = doc.CreateAttribute("android", "name", AndroidNamespace);
        name.Value = PermissionName;
        permission.Attributes.Append(name);
        root.PrependChild(permission);
        doc.Save(manifestPath);
        Debug.Log("GBU MR: Declared PICO spatial data permission in Android manifest.");
    }
}
