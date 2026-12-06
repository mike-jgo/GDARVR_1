using System.Collections.Generic;
using System.IO;
using UnityEditor;
using Oculus.Interaction;
using Oculus.Interaction.Editor.QuickActions;
using UnityEngine;

// The office around the benches. The room's two see-through walls (ROOM/Wall3 south, ROOM/Wall4 east)
// are hidden and rebuilt as solid walls with openings: windows (our Blender frames, a glass pane) and
// a door. The openings are blocked by invisible boxes so the player stays in. A server cabinet stands in the south-east corner, our office chair
// replaces the room's untextured one, and outside the windows there is a street of low buildings.
// Everything lives under ROOM/PC Room and is rebuilt by Add PC Bench. Room units are 6x real metres.
public static partial class PCBenchSetup
{
    const string RoomAdditionsName = "PC Room";
    const string ServerPackFolder = "Assets/Imported/iPoly3D/Server Room";

    // A hole in a wall: centre along the wall and width (room units), bottom and top heights.
    struct Opening
    {
        public float centre, width, bottom, top;
        public Opening(float centre, float width, float bottom, float top) { this.centre = centre; this.width = width; this.bottom = bottom; this.top = top; }
    }

    // Real sizes, in metres.
    const float WindowSize = 1.2f, WindowSill = 0.95f;
    const float DoorWidth = 1.04f, DoorHeight = 2.17f;   // the frame's outside
    const float ServerHeight = 1.8f;   // taller, it reaches the case table's info panel

    static void BuildRoom()
    {
        var room = GameObject.Find("ROOM");
        // Transform.Find also finds the glass walls once an earlier build has hidden them.
        var south = room != null ? room.transform.Find("Wall3") : null;
        var east = room != null ? room.transform.Find("Wall4") : null;
        var west = room != null ? room.transform.Find("Wall1") : null;
        var floor = room != null ? room.transform.Find("Floor") : null;
        if (south == null || east == null || west == null || floor == null)
        {
            Debug.LogWarning("PC room: ROOM walls or floor not found, room left as it is.");
            return;
        }
        var old = room.transform.Find(RoomAdditionsName);
        if (old != null) Undo.DestroyObjectImmediate(old.gameObject);
        var root = new GameObject(RoomAdditionsName).transform;
        Undo.RegisterCreatedObjectUndo(root.gameObject, "Build room");
        root.SetParent(room.transform, false);

        // The glass walls are measured while shown (a hidden renderer has no bounds), then hidden.
        Undo.RecordObject(south.gameObject, "Hide glass wall");
        Undo.RecordObject(east.gameObject, "Hide glass wall");
        south.gameObject.SetActive(true);
        east.gameObject.SetActive(true);
        var southBounds = south.GetComponent<Renderer>().bounds;
        var eastBounds = east.GetComponent<Renderer>().bounds;
        south.gameObject.SetActive(false);
        east.gameObject.SetActive(false);
        float floorTop = floor.GetComponent<Renderer>().bounds.max.y;
        var wallMaterial = west.GetComponent<Renderer>().sharedMaterial;

        float s = WorldScale;
        float sill = floorTop + WindowSill * s, windowTop = sill + WindowSize * s;
        float doorX = 1.5f;
        var southOpenings = new List<Opening>
        {
            new Opening(-6f, WindowSize * s, sill, windowTop),
            new Opening(doorX, DoorWidth * s, southBounds.min.y, floorTop + DoorHeight * s),
        };
        var eastOpenings = new List<Opening>
        {
            new Opening(-1f, WindowSize * s, sill, windowTop),
            new Opening(7.5f, WindowSize * s, sill, windowTop),
        };
        // Inward directions: the south wall faces +z, the east wall -x.
        Wall(root, "South Wall", southBounds, true, southOpenings, wallMaterial);
        Wall(root, "East Wall", eastBounds, false, eastOpenings, wallMaterial);

        var glass = WindowGlassMaterial();
        Vector3 southFace = new Vector3(0, 0, southBounds.max.z), eastFace = new Vector3(eastBounds.min.x, 0, 0);
        Window(root, new Vector3(-6f, (sill + windowTop) / 2, southBounds.center.z), Vector3.forward, glass);
        Window(root, new Vector3(eastBounds.center.x, (sill + windowTop) / 2, -1f), Vector3.left, glass);
        Window(root, new Vector3(eastBounds.center.x, (sill + windowTop) / 2, 7.5f), Vector3.left, glass);

        var door = InstantiateModel("Door", root);
        door.name = "Door";
        door.transform.localScale = Vector3.one * s;
        door.transform.SetPositionAndRotation(new Vector3(doorX, floorTop, southBounds.center.z), Quaternion.LookRotation(Vector3.back, Vector3.up));
        var packMaterial = ServerPackMaterial();

        // Server cabinet in the south-east corner: as modelled its glass door is on -x, so unturned it
        // faces the room with its back to the east wall.
        var server = PackModel(root, "server", "Server Cabinet", packMaterial);
        server.transform.rotation = Quaternion.identity;
        var serverBounds = RendererBounds(server);
        server.transform.localScale = Vector3.one * ServerHeight * s / serverBounds.size.y;
        serverBounds = RendererBounds(server);
        float gap = 0.03f * s;
        server.transform.position += new Vector3(eastFace.x - gap - serverBounds.extents.x, floorTop + serverBounds.extents.y,
            southFace.z + gap + serverBounds.extents.z) - serverBounds.center;
        AddBoxCollider(server);

        var westBounds = west.GetComponent<Renderer>().bounds;
        var north = room.transform.Find("Wall2");
        // Walls (and the door/window blockers) on their own layer: the head check greys only for them.
        int wallLayer = LayerMask.NameToLayer(PCBuildController.WallLayer);
        if (wallLayer >= 0)
            foreach (var wall in new[] { west, north, root.Find("South Wall"), root.Find("East Wall") })
                if (wall != null)
                    foreach (var t in wall.GetComponentsInChildren<Transform>(true))
                    {
                        Undo.RecordObject(t.gameObject, "Wall layer");
                        t.gameObject.layer = wallLayer;
                    }
        float northZ = north != null ? north.GetComponent<Renderer>().bounds.min.z : float.MaxValue;
        var chair = ReplaceChair(root, floorTop);
        Vector2 roomMin = new Vector2(westBounds.max.x, southBounds.max.z), roomMax = new Vector2(eastBounds.min.x, northZ);
        MakeMovable(chair, roomMin, roomMax);
        // The room's stools move too; they had no collider.
        foreach (var name in new[] { "Stool", "Stool (1)" })
        {
            var stool = room.transform.Find("Furniture/" + name);
            if (stool == null) continue;
            // Undo the last build's grab set-up first.
            for (int i = stool.childCount - 1; i >= 0; i--)
                if (stool.GetChild(i).name.StartsWith("ISDK_")) Object.DestroyImmediate(stool.GetChild(i).gameObject);
            if (stool.TryGetComponent<MovableChair>(out var oldMovableChair)) Object.DestroyImmediate(oldMovableChair);
            if (stool.TryGetComponent<Grabbable>(out var oldGrabbable)) Object.DestroyImmediate(oldGrabbable);
            if (stool.TryGetComponent<Rigidbody>(out var oldRigidbody)) Object.DestroyImmediate(oldRigidbody);
            if (stool.TryGetComponent<Collider>(out var oldCollider)) Object.DestroyImmediate(oldCollider);
            AddBoxCollider(stool.gameObject);
            MakeMovable(stool.gameObject, roomMin, roomMax);
        }
        BuildOutside(root);
        BuildWorkshopLighting(room.transform, root);
        AddRoomFlavor(room.transform, root);
        Debug.Log("PC_ROOM_OK: walls, windows, door, server cabinet, chair and street built under ROOM/" + RoomAdditionsName);
    }

    // A wall along x (alongX) or z, made of solid boxes around the openings and an invisible
    // collider in each opening.
    static void Wall(Transform root, string name, Bounds b, bool alongX, List<Opening> openings, Material material)
    {
        var wall = new GameObject(name).transform;
        wall.SetParent(root, false);
        openings.Sort((p, q) => p.centre.CompareTo(q.centre));
        float min = alongX ? b.min.x : b.min.z, max = alongX ? b.max.x : b.max.z;
        float cursor = min;
        int n = 0;
        foreach (var o in openings)
        {
            float left = o.centre - o.width / 2, right = o.centre + o.width / 2;
            WallPiece(wall, $"{name} {++n}", b, alongX, cursor, left, b.min.y, b.max.y, material);
            WallPiece(wall, $"{name} {++n}", b, alongX, left, right, b.min.y, o.bottom, material);
            WallPiece(wall, $"{name} {++n}", b, alongX, left, right, o.top, b.max.y, material);
            WallPiece(wall, $"{name} Blocker {n}", b, alongX, left, right, o.bottom, o.top, null);
            cursor = right;
        }
        WallPiece(wall, $"{name} {++n}", b, alongX, cursor, max, b.min.y, b.max.y, material);
    }

    static void WallPiece(Transform parent, string name, Bounds b, bool alongX, float from, float to, float bottom, float top, Material material)
    {
        if (to - from < 0.001f || top - bottom < 0.001f) return;
        var piece = GameObject.CreatePrimitive(PrimitiveType.Cube);
        piece.name = name;
        piece.transform.SetParent(parent, false);
        float along = (from + to) / 2, length = to - from;
        piece.transform.position = alongX ? new Vector3(along, (bottom + top) / 2, b.center.z) : new Vector3(b.center.x, (bottom + top) / 2, along);
        piece.transform.localScale = alongX ? new Vector3(length, top - bottom, b.size.z) : new Vector3(b.size.x, top - bottom, length);
        if (material != null) piece.GetComponent<Renderer>().sharedMaterial = material;
        else
        {
            // Only the collider: the player cannot walk out through a door or window.
            Object.DestroyImmediate(piece.GetComponent<MeshRenderer>());
            Object.DestroyImmediate(piece.GetComponent<MeshFilter>());
        }
    }

    // Our window frame in the opening, its room side facing `inward`, and a glass pane in the middle.
    static void Window(Transform root, Vector3 centre, Vector3 inward, Material glass)
    {
        var window = InstantiateModel("Window", root);
        window.name = "Window";
        window.transform.localScale = Vector3.one * WorldScale;
        window.transform.SetPositionAndRotation(centre, Quaternion.LookRotation(-inward, Vector3.up));
        var pane = GameObject.CreatePrimitive(PrimitiveType.Cube);
        Object.DestroyImmediate(pane.GetComponent<Collider>());
        pane.name = "Glass";
        pane.transform.SetParent(window.transform, false);
        pane.transform.localScale = new Vector3(WindowSize - 0.1f, WindowSize - 0.1f, 0.006f);
        var r = pane.GetComponent<Renderer>();
        r.sharedMaterial = glass;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }

    // A model from the Server Room pack, in our URP copy of its material (its glass slot, named
    // "transparency", in dark see-through glass).
    static GameObject PackModel(Transform root, string file, string name, Material material)
    {
        var asset = AssetDatabase.LoadAssetAtPath<GameObject>($"{ServerPackFolder}/Models/{file}.fbx");
        var go = (GameObject)PrefabUtility.InstantiatePrefab(asset, root);
        go.name = name;
        foreach (var r in go.GetComponentsInChildren<Renderer>())
        {
            var materials = r.sharedMaterials;
            for (int i = 0; i < materials.Length; i++)
                materials[i] = materials[i] != null && materials[i].name == "transparency" ? ServerGlassMaterial() : material;
            r.sharedMaterials = materials;
        }
        return go;
    }

    // The pack's materials use the built-in Standard shader (pink under URP); this is a URP copy.
    static Material ServerPackMaterial()
    {
        var source = AssetDatabase.LoadAssetAtPath<Material>($"{ServerPackFolder}/Materials/Server_Material.mat");
        var m = Mat("Server Pack", Color.white);
        m.SetTexture("_BaseMap", source.GetTexture("_MainTex"));
        m.EnableKeyword("_EMISSION");
        m.SetTexture("_EmissionMap", source.GetTexture("_EmissionMap"));
        m.SetColor("_EmissionColor", source.GetColor("_EmissionColor"));
        m.SetFloat("_Smoothness", 0.3f);
        m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        EditorUtility.SetDirty(m);
        return m;
    }

    static Material WindowGlassMaterial() => GlassMaterial("Window Glass", new Color(0.75f, 0.88f, 0.95f, 0.12f));

    static Material ServerGlassMaterial() => GlassMaterial("Server Glass", new Color(0.04f, 0.06f, 0.08f, 0.6f));

    static Material GlassMaterial(string name, Color color)
    {
        var m = Mat(name, color);
        m.SetFloat("_Surface", 1f);
        m.SetFloat("_Blend", 0f);
        m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
        m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        m.SetFloat("_ZWrite", 0f);
        m.SetFloat("_Smoothness", 0.95f);
        m.SetOverrideTag("RenderType", "Transparent");
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        EditorUtility.SetDirty(m);
        return m;
    }

    static void AddBoxCollider(GameObject go)
    {
        var local = LocalBounds(go.transform, go);
        var box = go.AddComponent<BoxCollider>();
        box.center = local.center;
        box.size = local.size;
    }

    // Hides the room's untextured chair and puts our office chair at the end of the Stage 1 desk,
    // facing it squarely: turned at an angle its footprint would reach the south wall or the
    // player's standing spot (ClearStandingSpot keeps 0.35 m clear).
    static GameObject ReplaceChair(Transform root, float floorTop)
    {
        var old = GameObject.Find("ROOM/OfficeChair1");
        if (old != null)
        {
            Undo.RecordObject(old, "Hide old chair");
            old.SetActive(false);
        }
        var chair = InstantiateModel("Office Chair", root);
        chair.name = "Office Chair";
        chair.transform.localScale = Vector3.one * WorldScale;
        chair.transform.SetPositionAndRotation(new Vector3(-4.3f, floorTop, -9.75f), Quaternion.LookRotation(Vector3.right, Vector3.up));
        AddBoxCollider(chair);
        return chair;
    }

    // Lines shown when the player touches the furniture (FingerPoke). The two work tables have none:
    // hands brush them all the time while building.
    static void AddRoomFlavor(Transform room, Transform pcRoom)
    {
        void Add(string path, string title, string text)
        {
            var t = room.Find(path);
            if (t != null) AddFlavor(t.gameObject, title, text);
        }
        Add("Furniture/Stool", "Stool", "Grab it to move it.");
        Add("Furniture/Stool (1)", "Stool", "Grab it to move it.");
        Add("Furniture/Closet", "Closet", "Spare cables, boxes and anti-static bags.");
        Add("Furniture/Table1", "Side table", "Nothing to build here.");
        Add("Furniture/Table2", "Spare bench", "Room for another build.");
        Add("Objects/Keyboard (1)", "Keyboard", "USB keyboard for the office PCs.");
        Add("Objects/Mousepad", "Mouse pad", "Gives the mouse a steady surface.");
        Add("Objects/Mouse", "Mouse", "USB optical mouse.");
        Add("Objects/Pencil", "Pencil", "For labelling cables.");
        Add("Objects/PencilHolder", "Pencil holder", "Pens and pencils.");
        Add("Objects/PenBlue", "Pen", "For notes.");
        Add("Objects/PenRed", "Pen", "For notes.");
        Add("Objects/FountainPen", "Fountain pen", "Someone's good pen.");
        Add("Objects/CPU", "Office PC", "A finished tower, built like yours.");
        Add("Objects/FireExtinguisher", "Fire extinguisher", "CO2, safe on electrical fires. Never use water on electronics.");
        Add("Objects/JewelryBox", "Small box", "Keeps spare screws from getting lost.");
        Add("Objects/Smartphone", "Phone", "Someone left their phone here.");
        Add("Objects/SpiralNotebook", "Notebook", "Build notes: what goes where.");
        Add("Objects/SpiralNotebook (1)", "Notebook", "Build notes: what goes where.");
        Add("Objects/Scissors", "Scissors", "For cable ties, never for wires.");
        Add("Objects/Flashlight", "Flashlight", "Lights up the inside of a dark case.");
        Add("Objects/Coaster", "Coaster", "Keep drinks off the bench.");
        Add("Objects/Mug", "Mug", "Keep drinks away from open PCs.");
        var caseTableObject = room.Find("Furniture/Table2 (1)");
        Bounds? caseTable = caseTableObject != null ? RendererBounds(caseTableObject.gameObject) : (Bounds?)null;
        foreach (Transform t in room.Find("Objects"))
            if (t.name.StartsWith("PC Monitor")) AddFlavor(t.gameObject, "Office monitor", "Same model as the one on the case table.");
        foreach (Transform t in pcRoom)
        {
            if (t.name == "Window")
            {
                // Not the one behind the case table: hands reach past it for the tool shelf.
                if (caseTable.HasValue && t.position.z > caseTable.Value.min.z && t.position.z < caseTable.Value.max.z) continue;
                AddFlavor(t.gameObject, "Window", "The street outside.");
            }
            else if (t.name == "Door") AddFlavor(t.gameObject, "Door", "Finish the build first.");
            else if (t.name == "Server Cabinet") AddFlavor(t.gameObject, "Server cabinet", "A rack for servers and network gear.");
            else if (t.name == "Office Chair") AddFlavor(t.gameObject, "Office chair", "Grab it to move it.");
        }
    }

    // Grab (hand or grip) slides the chair over the floor; it stays upright and inside the room
    // (`min`/`max` are the walls' inner faces, x and z).
    static void MakeMovable(GameObject chair, Vector2 min, Vector2 max)
    {
        QuickActionsAPI.AddGrabInteraction(chair);
        var body = chair.GetComponent<Rigidbody>();
        body.isKinematic = true;
        body.useGravity = false;
        var grabSettings = new SerializedObject(chair.GetComponent<Grabbable>());
        grabSettings.FindProperty("_kinematicWhileSelected").boolValue = true;
        grabSettings.FindProperty("_throwWhenUnselected").boolValue = false;
        grabSettings.ApplyModifiedPropertiesWithoutUndo();
        var movable = chair.AddComponent<MovableChair>();
        movable.floorY = chair.transform.position.y;
        var b = RendererBounds(chair);
        float margin = Mathf.Max(b.extents.x, b.extents.z);
        movable.roomMin = min + Vector2.one * margin;
        movable.roomMax = max - Vector2.one * margin;
    }

    // Ground, a pavement round the building, two roads and rows of low buildings east and south.
    static void BuildOutside(Transform root)
    {
        var outside = new GameObject("Outside").transform;
        Undo.RegisterCreatedObjectUndo(outside.gameObject, "Build exterior");
        outside.SetParent(root, false);
        Slab(outside, "Ground", new Vector3(0, -0.1f, 0), new Vector3(800, 0.1f, 800), Mat("Outdoor Ground", new Color(0.34f, 0.4f, 0.29f)));
        Slab(outside, "Pavement", new Vector3(0, -0.04f, 0), new Vector3(80, 0.1f, 80), Mat("Outdoor Pavement", new Color(0.66f, 0.66f, 0.61f)));
        var road = Mat("Outdoor Road", new Color(0.2f, 0.23f, 0.25f));
        Slab(outside, "Road East", new Vector3(58, -0.07f, 0), new Vector3(30, 0.1f, 800), road);
        Slab(outside, "Road South", new Vector3(0, -0.07f, -58), new Vector3(800, 0.1f, 30), road);

        var facade = FacadeTexture();
        var tints = new[] { new Color(0.87f, 0.83f, 0.73f), new Color(0.71f, 0.76f, 0.72f), new Color(0.64f, 0.73f, 0.79f) };
        var materials = new Material[tints.Length];
        for (int i = 0; i < tints.Length; i++)
        {
            materials[i] = Mat($"Facade {(char)('A' + i)}", tints[i]);
            materials[i].SetTexture("_BaseMap", facade);
            EditorUtility.SetDirty(materials[i]);
        }
        var random = new System.Random(7);
        int index = 0;
        // East row: along z, beyond the east road. South row: along x, beyond the south road.
        for (float along = -260; along < 260;)
        {
            float width = Range(random, 30, 55), depth = Range(random, 35, 60), height = Range(random, 24, 42);
            Building(outside, $"Building {++index}", new Vector3(80 + depth / 2, 0, along + width / 2), new Vector3(depth, height, width), materials[random.Next(materials.Length)]);
            along += width + Range(random, 4, 12);
        }
        for (float along = -260; along < 260;)
        {
            float width = Range(random, 30, 55), depth = Range(random, 35, 60), height = Range(random, 24, 42);
            Building(outside, $"Building {++index}", new Vector3(along + width / 2, 0, -80 - depth / 2), new Vector3(width, height, depth), materials[random.Next(materials.Length)]);
            along += width + Range(random, 4, 12);
        }
        // A more distant, hazier skyline beyond the low street frontage.
        for (float along = -260; along < 260; along += 68)
        {
            float height = Range(random, 48, 96);
            Building(outside, $"Skyline East {along}", new Vector3(220, 0, along), new Vector3(42, height, 48), materials[2]);
            Building(outside, $"Skyline South {along}", new Vector3(along, 0, -220), new Vector3(48, height * 0.8f, 42), materials[1]);
        }
        BuildStreetDetails(outside);
        foreach (var renderer in outside.GetComponentsInChildren<Renderer>())
            foreach (var material in renderer.sharedMaterials) AssetDatabase.SaveAssetIfDirty(material);
    }

    static float Range(System.Random random, float min, float max) => min + (float)random.NextDouble() * (max - min);

    static void Slab(Transform parent, string name, Vector3 centre, Vector3 size, Material material)
    {
        var slab = GameObject.CreatePrimitive(PrimitiveType.Cube);
        Object.DestroyImmediate(slab.GetComponent<Collider>());
        slab.name = name;
        slab.transform.SetParent(parent, false);
        slab.transform.position = centre;
        slab.transform.localScale = size;
        slab.GetComponent<Renderer>().sharedMaterial = material;
    }

    // One storey of the facade texture is this many room units (3 m).
    const float FacadeBay = 18f;

    // A box building standing on the ground at `foot`, its walls mapped in storeys so the windows
    // keep their size; the roof takes a plain corner of the texture.
    static void Building(Transform parent, string name, Vector3 foot, Vector3 size, Material material)
    {
        var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
        go.transform.SetParent(parent, false);
        go.transform.position = foot;
        var mesh = new Mesh { name = name };
        var vertices = new List<Vector3>();
        var normals = new List<Vector3>();
        var uvs = new List<Vector2>();
        var triangles = new List<int>();
        float hx = size.x / 2, hz = size.z / 2, h = size.y;
        void Face(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 normal, float width, bool roof)
        {
            int i = vertices.Count;
            vertices.AddRange(new[] { a, b, c, d });
            for (int k = 0; k < 4; k++) normals.Add(normal);
            if (roof) for (int k = 0; k < 4; k++) uvs.Add(new Vector2(0.02f, 0.02f));
            else uvs.AddRange(new[] { new Vector2(0, 0), new Vector2(width / FacadeBay, 0), new Vector2(width / FacadeBay, h / FacadeBay), new Vector2(0, h / FacadeBay) });
            triangles.AddRange(new[] { i, i + 2, i + 1, i, i + 3, i + 2 });
        }
        // Each face's corners go anticlockwise seen from outside, bottom left first.
        Face(new Vector3(-hx, 0, -hz), new Vector3(hx, 0, -hz), new Vector3(hx, h, -hz), new Vector3(-hx, h, -hz), Vector3.back, size.x, false);
        Face(new Vector3(hx, 0, hz), new Vector3(-hx, 0, hz), new Vector3(-hx, h, hz), new Vector3(hx, h, hz), Vector3.forward, size.x, false);
        Face(new Vector3(-hx, 0, hz), new Vector3(-hx, 0, -hz), new Vector3(-hx, h, -hz), new Vector3(-hx, h, hz), Vector3.left, size.z, false);
        Face(new Vector3(hx, 0, -hz), new Vector3(hx, 0, hz), new Vector3(hx, h, hz), new Vector3(hx, h, -hz), Vector3.right, size.z, false);
        Face(new Vector3(-hx, h, -hz), new Vector3(hx, h, -hz), new Vector3(hx, h, hz), new Vector3(-hx, h, hz), Vector3.up, 0, true);
        mesh.SetVertices(vertices);
        mesh.SetNormals(normals);
        mesh.SetUVs(0, uvs);
        mesh.SetTriangles(triangles, 0);
        mesh.RecalculateBounds();
        go.GetComponent<MeshFilter>().sharedMesh = mesh;
        go.GetComponent<MeshRenderer>().sharedMaterial = material;
        Slab(go.transform, "Roof coping", foot + Vector3.up * (h + 0.3f), new Vector3(size.x + 0.8f, 0.6f, size.z + 0.8f),
            Mat("Building Coping", new Color(0.32f, 0.37f, 0.38f)));
    }

    // One window bay per tile: white wall (the material tints it) round a dark window.
    static Texture2D FacadeTexture()
    {
        string path = $"{MaterialFolder}/Daylight Facade.png";
        var existing = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        if (existing != null) return existing;
        EnsureFolder(MaterialFolder);
        const int size = 128;
        var tex = new Texture2D(size, size, TextureFormat.RGB24, false);
        var wall = Color.white;
        var frame = new Color(0.48f, 0.53f, 0.53f);
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                bool inFrame = x >= 18 && x < 110 && y >= 34 && y < 112;
                bool inGlass = x >= 22 && x < 106 && y >= 38 && y < 108;
                bool mullion = x >= 62 && x < 66;
                var glass = Color.Lerp(new Color(0.21f, 0.32f, 0.39f), new Color(0.5f, 0.64f, 0.7f), y / 128f);
                var color = inGlass && !mullion ? glass : inFrame ? frame : wall;
                if (y < 4) color = new Color(0.78f, 0.8f, 0.78f); // Floor band.
                if (x >= 16 && x < 112 && y >= 30 && y < 34) color = new Color(0.92f, 0.93f, 0.9f); // Sill.
                tex.SetPixel(x, y, color);
            }
        File.WriteAllBytes(path, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(path);
        var importer = (TextureImporter)AssetImporter.GetAtPath(path);
        importer.wrapMode = TextureWrapMode.Repeat;
        importer.anisoLevel = 4;
        importer.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }
}
