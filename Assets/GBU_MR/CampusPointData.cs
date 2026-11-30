using System;
using System.Collections.Generic;
using UnityEngine;

// Coordinates are in the calibrated sandbox frame, never device world space.
[Serializable]
public class CampusPointData
{
    public int version = 2;
    public List<Point> points = new List<Point>();

    [Serializable]
    public class Point
    {
        public string id;
        public Vector3 localPosition;
    }

    public bool TryGet(string id, out Vector3 position)
    {
        foreach (var point in points)
            if (point.id == id) { position = point.localPosition; return true; }
        position = Vector3.zero;
        return false;
    }

    public void Set(string id, Vector3 position)
    {
        foreach (var point in points)
            if (point.id == id) { point.localPosition = position; return; }
        points.Add(new Point { id = id, localPosition = position });
    }

    public static bool TryParse(string json, out CampusPointData data)
    {
        data = null;
        try
        {
            // Require the schema marker, rather than accepting field initializers.
            if (string.IsNullOrWhiteSpace(json) || !json.Contains("\"version\"") || !json.Contains("\"points\"")) return false;
            var candidate = JsonUtility.FromJson<CampusPointData>(json);
            if (candidate == null || candidate.version != 2 || candidate.points == null) return false;
            var ids = new HashSet<string>();
            foreach (var point in candidate.points)
                if (point == null || string.IsNullOrWhiteSpace(point.id) || !ids.Add(point.id) || !IsFinite(point.localPosition)) return false;
            data = candidate;
            return true;
        }
        catch (Exception) { return false; }
    }

    public static bool IsFinite(Vector3 value)
    {
        return !(float.IsNaN(value.x) || float.IsNaN(value.y) || float.IsNaN(value.z) ||
                 float.IsInfinity(value.x) || float.IsInfinity(value.y) || float.IsInfinity(value.z));
    }
}
