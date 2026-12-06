using System;
using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(menuName = "GBU MR/Building Catalog", fileName = "CampusBuildings")]
public class CampusBuildingCatalog : ScriptableObject
{
    [Serializable]
    public class Building
    {
        [Tooltip("Stable key for saved positions. Keep this unchanged when renaming or reordering.")]
        public string id;
        public string displayName;
        [TextArea(2, 6)] public string description;
        [Min(0.02f)] public float labelHeight = 0.15f;
    }

    public List<Building> buildings = new List<Building>();

    public bool Validate(out string error)
    {
        var ids = new HashSet<string>();
        // An empty runtime catalog is valid after the developer deletes every building.
        if (buildings == null)
        {
            error = "建筑资料为空，请在 Unity 中配置";
            return false;
        }
        foreach (var building in buildings)
        {
            if (building == null || string.IsNullOrWhiteSpace(building.id) ||
                string.IsNullOrWhiteSpace(building.displayName) || !ids.Add(building.id))
            {
                error = "建筑资料有空名称或重复编号，请检查";
                return false;
            }
        }
        error = null;
        return true;
    }
}
