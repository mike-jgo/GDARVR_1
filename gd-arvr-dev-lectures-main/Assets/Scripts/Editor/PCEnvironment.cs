using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

// Lighting and window scenery, built in room units (six units per real metre).
public static partial class PCBenchSetup
{
    [MenuItem("VR PC Builder/Refresh Lighting and Exterior")]
    public static void RefreshEnvironment()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            Debug.LogError("Stop Play Mode before refreshing the environment.");
            return;
        }
        var room = GameObject.Find("ROOM");
        var additions = room != null ? room.transform.Find(RoomAdditionsName) : null;
        if (additions == null)
        {
            Debug.LogError("Build the PC room before refreshing its environment.");
            return;
        }
        var outside = additions.Find("Outside");
        if (outside != null) Undo.DestroyObjectImmediate(outside.gameObject);
        BuildOutside(additions);
        BuildWorkshopLighting(room.transform, additions);
        EditorSceneManager.MarkSceneDirty(room.scene);
        Debug.Log("PC_ENVIRONMENT_OK: refreshed lighting and exterior; scene ready to save.");
    }

    static void BuildWorkshopLighting(Transform room, Transform additions)
    {
        var ceiling = room.Find("Ceiling").GetComponent<Renderer>();
        Undo.RecordObject(ceiling, "Workshop ceiling");
        ceiling.sharedMaterial = Mat("Workshop Ceiling", new Color(0.75f, 0.78f, 0.75f));
        PrefabUtility.RecordPrefabInstancePropertyModifications(ceiling);
        var wallMaterial = Mat("Workshop Wall", new Color(0.28f, 0.4f, 0.42f));
        foreach (var wall in new[] { room.Find("Wall1"), room.Find("Wall2"), additions.Find("South Wall"), additions.Find("East Wall") })
            foreach (var renderer in wall.GetComponentsInChildren<Renderer>())
            {
                Undo.RecordObject(renderer, "Workshop wall");
                renderer.sharedMaterial = wallMaterial;
                PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
            }

        var sun = GameObject.Find("Directional Light").GetComponent<Light>();
        Undo.RecordObject(sun, "Workshop daylight");
        Undo.RecordObject(sun.transform, "Workshop daylight");
        sun.transform.rotation = Quaternion.Euler(38, 315, 0);
        sun.color = new Color(1f, 0.93f, 0.81f);
        sun.intensity = 1.45f;
        sun.shadows = LightShadows.Soft;
        sun.shadowBias = 0.03f;
        sun.shadowNormalBias = 0.2f;
        RenderSettings.sun = sun;

        // Four existing ceiling spots provide broad, neutral fill. The old area lights were
        // unbaked; keeping one shadowed sun avoids adding realtime shadow maps for VR.
        foreach (var light in room.GetComponentsInChildren<Light>(true))
        {
            Undo.RecordObject(light, "Workshop fill lighting");
            if (light.type == LightType.Rectangle || light.type == LightType.Disc) light.enabled = false;
            if (light.type == LightType.Spot)
            {
                light.enabled = true;
                light.color = new Color(0.98f, 0.97f, 0.93f);
                light.intensity = 100f;
                light.range = 26;
                light.spotAngle = 110;
                light.innerSpotAngle = 70;
                light.shadows = LightShadows.None;
            }
            PrefabUtility.RecordPrefabInstancePropertyModifications(light);
        }
        string diffuserPath = MaterialFolder + "/Ceiling Diffuser.mat";
        var diffuser = AssetDatabase.LoadAssetAtPath<Material>(diffuserPath);
        if (diffuser == null)
        {
            diffuser = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            AssetDatabase.CreateAsset(diffuser, diffuserPath);
        }
        diffuser.color = new Color(0.87f, 0.89f, 0.84f);
        EditorUtility.SetDirty(diffuser);
        var housing = Mat("Ceiling Fixture Housing", new Color(0.22f, 0.26f, 0.27f));
        foreach (var renderer in room.Find("Lights").GetComponentsInChildren<Renderer>())
        {
            Undo.RecordObject(renderer, "Ceiling fixture finish");
            renderer.sharedMaterial = renderer.name == "Cube" ? diffuser : housing;
            PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
        }
        string skyPath = MaterialFolder + "/Workshop Sky.mat";
        var sky = AssetDatabase.LoadAssetAtPath<Material>(skyPath);
        if (sky == null)
        {
            sky = new Material(Shader.Find("Skybox/Procedural"));
            AssetDatabase.CreateAsset(sky, skyPath);
        }
        sky.SetFloat("_SunDisk", 2);
        sky.SetFloat("_SunSize", 0.025f);
        sky.SetFloat("_AtmosphereThickness", 0.85f);
        sky.SetColor("_SkyTint", new Color(0.65f, 0.72f, 0.8f));
        sky.SetColor("_GroundColor", new Color(0.55f, 0.56f, 0.54f));
        sky.SetFloat("_Exposure", 1.15f);
        EditorUtility.SetDirty(sky);
        RenderSettings.skybox = sky;
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.78f, 0.82f, 0.85f);
        RenderSettings.ambientEquatorColor = new Color(0.6f, 0.64f, 0.66f);
        RenderSettings.ambientGroundColor = new Color(0.42f, 0.44f, 0.45f);
        RenderSettings.reflectionIntensity = 0.7f;
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Linear;
        RenderSettings.fogColor = new Color(0.68f, 0.76f, 0.8f);
        RenderSettings.fogStartDistance = 65;
        RenderSettings.fogEndDistance = 330;
        DynamicGI.UpdateEnvironment();
        foreach (var material in new[] { ceiling.sharedMaterial, wallMaterial, sky, diffuser, housing })
            AssetDatabase.SaveAssetIfDirty(material);
    }

    static void BuildStreetDetails(Transform outside)
    {
        var curb = Mat("Street Curb", new Color(0.72f, 0.72f, 0.66f));
        Slab(outside, "East curb", new Vector3(41, 0.2f, 0), new Vector3(0.8f, 0.4f, 180), curb);
        Slab(outside, "South curb", new Vector3(0, 0.2f, -41), new Vector3(180, 0.4f, 0.8f), curb);
        var paint = Mat("Road Marking", new Color(0.86f, 0.85f, 0.72f));
        for (int along = -140; along <= 140; along += 18)
        {
            Slab(outside, "East lane dash", new Vector3(58, -0.012f, along), new Vector3(0.5f, 0.02f, 8), paint);
            Slab(outside, "South lane dash", new Vector3(along, -0.012f, -58), new Vector3(8, 0.02f, 0.5f), paint);
        }
        for (int i = 0; i < 4; i++)
        {
            StreetTree(outside, new Vector3(35, 0.01f, -30 + i * 23), i);
            StreetTree(outside, new Vector3(-32 + i * 23, 0.01f, -35), i + 4);
        }
        foreach (var renderer in outside.GetComponentsInChildren<Renderer>())
            GameObjectUtility.SetStaticEditorFlags(renderer.gameObject, StaticEditorFlags.BatchingStatic);
    }

    // Rounded, clustered crowns and a raised planter suit the existing simplified office art.
    // All geometry is scenery: no colliders or interaction components outside the windows.
    static void StreetTree(Transform outside, Vector3 foot, int index)
    {
        var tree = new GameObject("Street tree " + (index + 1)).transform;
        tree.SetParent(outside, false);
        var stone = Mat("Planter Stone", new Color(0.42f, 0.46f, 0.43f));
        var soil = Mat("Planter Soil", new Color(0.22f, 0.24f, 0.18f));
        Slab(tree, "Planter", foot + Vector3.up * 1.2f, new Vector3(5.6f, 2.4f, 5.6f), stone);
        Slab(tree, "Soil", foot + Vector3.up * 2.42f, new Vector3(4.8f, 0.1f, 4.8f), soil);
        var trunk = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        trunk.name = "Trunk";
        trunk.transform.SetParent(tree, false);
        trunk.transform.position = foot + Vector3.up * 7;
        trunk.transform.localScale = new Vector3(0.8f, 5, 0.8f);
        Object.DestroyImmediate(trunk.GetComponent<Collider>());
        trunk.GetComponent<Renderer>().sharedMaterial = Mat("Tree Bark", new Color(0.34f, 0.29f, 0.21f));
        var shades = new[] { new Color(0.26f, 0.37f, 0.21f), new Color(0.36f, 0.46f, 0.27f), new Color(0.43f, 0.52f, 0.31f) };
        for (int i = 0; i < 3; i++)
        {
            var crown = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            crown.name = "Crown " + (i + 1);
            crown.transform.SetParent(tree, false);
            float angle = (i * 120 + index * 47) * Mathf.Deg2Rad;
            crown.transform.position = foot + new Vector3(Mathf.Cos(angle) * 1.8f, 13 + i * 1.2f, Mathf.Sin(angle) * 1.8f);
            crown.transform.localScale = new Vector3(6.2f, 7 + i, 6);
            Object.DestroyImmediate(crown.GetComponent<Collider>());
            crown.GetComponent<Renderer>().sharedMaterial = Mat("Tree Leaves " + i, shades[i]);
        }
    }
}
