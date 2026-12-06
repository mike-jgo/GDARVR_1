using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Upgrade the team's renderers in place: their transforms, collider and socket references stay put.
public static partial class PCBenchSetup
{
    const string MotherboardModel = ModelFolder + "/Motherboard Detail.fbx";
    const string MotherboardTextures = PreviewFolder + "/Motherboard";

    [MenuItem("VR PC Builder/Refresh Motherboard Visuals")]
    public static void RefreshMotherboardVisuals()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            Debug.LogError("Stop Play Mode before refreshing motherboard visuals.");
            return;
        }
        var root = GameObject.Find(RootName);
        if (root == null) return;
        foreach (var part in root.GetComponentsInChildren<PCPart>(true))
            if (part.partName == "Motherboard")
            {
                Undo.RegisterFullObjectHierarchyUndo(part.gameObject, "Motherboard visual detail");
                ApplyMotherboardVisuals(part.gameObject);
                Undo.RecordObject(part, "Motherboard preview");
                part.preview = RenderPreview(part.gameObject);
                foreach (var component in part.GetComponentsInChildren<Component>(true))
                    if (component != null) PrefabUtility.RecordPrefabInstancePropertyModifications(component);
                EditorSceneManager.MarkSceneDirty(root.scene);
                Debug.Log("PC_MOTHERBOARD_VISUALS_OK: detailed meshes and PCB maps; anchors unchanged.");
            }
    }

    static void ApplyMotherboardVisuals(GameObject board)
    {
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(MotherboardModel);
        if (model == null) throw new System.Exception("Export Motherboard Detail with Tools/Blender/export_fbx.py first.");
        var meshes = new Dictionary<string, MeshRenderer>();
        foreach (var renderer in model.GetComponentsInChildren<MeshRenderer>()) meshes.Add(renderer.name, renderer);
        var targets = new Dictionary<MeshRenderer, MeshRenderer>();
        foreach (var renderer in board.GetComponentsInChildren<MeshRenderer>())
        {
            string key = MotherboardMeshName(board.transform, renderer.transform);
            if (key == null) continue;
            var source = meshes[key];
            var original = renderer.GetComponent<MeshFilter>().sharedMesh.bounds;
            var replacement = source.GetComponent<MeshFilter>().sharedMesh.bounds;
            if (Vector3.Distance(original.center, replacement.center) > 0.0001f
                || Vector3.Distance(original.size, replacement.size) > 0.0001f)
                throw new System.Exception($"Motherboard mesh {key} would change the {renderer.name} anchor bounds.");
            targets.Add(renderer, source);
        }
        foreach (var name in new[] { "PCB Albedo", "PCB Metal", "PCB Normal" })
        {
            var importer = (TextureImporter)AssetImporter.GetAtPath($"{MotherboardTextures}/{name}.png");
            importer.textureType = name == "PCB Normal" ? TextureImporterType.NormalMap : TextureImporterType.Default;
            importer.sRGBTexture = name == "PCB Albedo";
            importer.mipmapEnabled = true;
            importer.maxTextureSize = 2048;
            importer.anisoLevel = 4;
            importer.SaveAndReimport();
        }
        foreach (var pair in targets)
        {
            var materials = new Material[pair.Value.sharedMaterials.Length];
            for (int i = 0; i < materials.Length; i++) materials[i] = MotherboardMaterial(pair.Value.sharedMaterials[i]);
            pair.Key.GetComponent<MeshFilter>().sharedMesh = pair.Value.GetComponent<MeshFilter>().sharedMesh;
            pair.Key.sharedMaterials = materials;
        }
        var detail = board.transform.Find("Surface Components");
        if (detail == null)
        {
            detail = new GameObject("Surface Components", typeof(MeshFilter), typeof(MeshRenderer)).transform;
            detail.SetParent(board.transform, false);
        }
        var sourceDetail = meshes["Surface Components"];
        detail.localScale = Vector3.one * 10; // Team board units are one tenth of a real metre.
        detail.gameObject.layer = board.layer;
        detail.GetComponent<MeshFilter>().sharedMesh = sourceDetail.GetComponent<MeshFilter>().sharedMesh;
        var detailMaterials = new Material[sourceDetail.sharedMaterials.Length];
        for (int i = 0; i < detailMaterials.Length; i++) detailMaterials[i] = MotherboardMaterial(sourceDetail.sharedMaterials[i]);
        detail.GetComponent<MeshRenderer>().sharedMaterials = detailMaterials;
    }

    static string MotherboardMeshName(Transform board, Transform mesh)
    {
        if (mesh.parent == board) return mesh.name == "Cube" ? "PCB" : null;
        switch (mesh.parent.name)
        {
            case "CPU": return mesh.name == "CPUPort" ? "CPU Socket" : mesh.localScale.z > mesh.localScale.x ? "VRM Heatsink" : "CPU Bracket";
            case "BackPanel": return mesh.name == "Cube (1)" ? "Rear USB" : "Rear Network";
            case "SSD": return "DIMM Slot";
            case "Ports": return mesh.name == "Cube (1)" ? "ATX Header" : mesh.name == "Cube (2)" || mesh.name == "Cube (3)" ? "Small Header" : "SATA Header";
            case "CardPorts":
                if (mesh.name == "Cube (5)") return "Chipset Heatsink";
                if (mesh.name == "Cylinder") return "Battery Holder";
                if (mesh.name == "Cylinder (1)") return "Battery Cell";
                return "PCIe Slot";
            default: return null;
        }
    }

    static Material MotherboardMaterial(Material source)
    {
        var material = Mat(source.name, source.name == "MB PCB" ? Color.white : source.color);
        material.SetFloat("_Metallic", source.name == "MB Silver" ? 0.85f : source.name == "MB Gold" ? 0.8f : 0);
        material.SetFloat("_Smoothness", source.name == "MB Silver" ? 0.65f : 0.3f);
        if (source.name == "MB PCB")
        {
            material.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(MotherboardTextures + "/PCB Albedo.png"));
            material.SetTexture("_MetallicGlossMap", AssetDatabase.LoadAssetAtPath<Texture2D>(MotherboardTextures + "/PCB Metal.png"));
            material.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>(MotherboardTextures + "/PCB Normal.png"));
            material.SetFloat("_BumpScale", 0.25f);
            material.EnableKeyword("_NORMALMAP");
            material.EnableKeyword("_METALLICSPECGLOSSMAP");
        }
        EditorUtility.SetDirty(material);
        AssetDatabase.SaveAssetIfDirty(material);
        return material;
    }
}
