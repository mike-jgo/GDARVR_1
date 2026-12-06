using UnityEditor;
using UnityEngine;

// Wraps our Blender part models (Assets/Models/PCBuilder/*.fbx, made by
// Tools/Blender/pc_part_models.py, exported by export_fbx.py) in prefabs that face our part conventions: front -z, up +y.
// Blender's FBX export arrives turned 180 degrees about y, so each model is turned back here.
public static partial class PCBenchSetup
{
    const string ModelFolder = "Assets/Models/PCBuilder";
    const string ModelPrefabFolder = "Assets/Prefabs/PCBuilder/Models";
    static readonly string[] PartModels = { "Case", "PSU", "Case Fan", "Thermal Paste", "Screwdriver", "Screw", "CPU Cooler", "GPU", "GPU Large", "SSD", "Phone", "Monitor", "HDMI Plug",
                                                 "ATX Plug", "8-pin Plug", "Power Plug", "EPS Header", "Power Strip", "USB Stick",
                                                 "Office Chair", "Door", "Window", "Parts Rack", "RAM Spreader DDR4", "RAM Spreader DDR5", "Cleaning Cloth" };

    [MenuItem("VR PC Builder/Build Part Models")]
    static void BuildPartModels()
    {
        EnsureFolder(ModelPrefabFolder);
        foreach (var name in PartModels)
        {
            string path = $"{ModelFolder}/{name}.fbx";
            var fbx = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (fbx == null)
            {
                Debug.LogError($"Part model missing: {path}");
                continue;
            }
            var root = new GameObject(name);
            var model = (GameObject)PrefabUtility.InstantiatePrefab(fbx, root.transform);
            model.name = "Model";
            model.transform.localRotation = Quaternion.Euler(0, 180, 0);
            PrefabUtility.SaveAsPrefabAsset(root, $"{ModelPrefabFolder}/{name}.prefab");
            Object.DestroyImmediate(root);
        }
        AssetDatabase.SaveAssets();
        Debug.Log($"PC_PART_MODELS_OK: saved to {ModelPrefabFolder}");
    }

    // An instance of one of our part models (Build Part Models must have run).
    static GameObject InstantiateModel(string name, Transform parent)
    {
        string path = $"{ModelPrefabFolder}/{name}.prefab";
        var asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (asset == null) throw new System.Exception($"{path} not found. Run VR PC Builder > Build Part Models first.");
        var go = (GameObject)PrefabUtility.InstantiatePrefab(asset, parent);
        go.transform.localPosition = Vector3.zero;
        go.transform.localRotation = Quaternion.identity;
        return go;
    }
}
