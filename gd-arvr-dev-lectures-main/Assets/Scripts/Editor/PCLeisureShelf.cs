using System.Collections.Generic;
using TMPro;
using UnityEditor;
using UnityEngine;

// Leisure's parts shelf: a two-level rack on the floor to the right of the Stage 1 desk, facing
// the player's spot, with other parts to build with. Two fit the board (an 8-core AX4 CPU, faster
// DDR4 and a bigger graphics card), two do not (an AX5 CPU, DDR5 sticks) and say why when they are
// held to the slot. They share the build parts' sockets (PCPart.isAlternative), so whichever is in
// counts. LeisureShelf shows the rack only in Leisure.
public static partial class PCBenchSetup
{
    const float ShelfLow = 0.70f, ShelfHigh = 1.00f;   // board tops above the floor

    static void BuildLeisureShelf(Transform root, PCBuildController controller, BoardAssembly assembly,
        Transform cpuSocket, Transform[] dimmSockets, Transform gpuSocket, Renderer cpuPort, Renderer[] dimms, Renderer pcie)
    {
        // The rack's spot, in the bench's metres. The floor is 0.745 m under the desk top (the bench is
        // not scaled into the room yet, so it cannot be measured here).
        Vector3 spot = new Vector3(0.78f, 0, -1.08f);
        const float floor = -0.745f;
        Vector3 player = new Vector3(0, 0, -0.55f);
        Vector3 away = spot - player;
        away.y = 0;
        var turn = Quaternion.LookRotation(away.normalized, Vector3.up);   // the rack's front (-z) faces the player

        var shelf = new GameObject("Leisure Shelf").transform;
        shelf.SetParent(root, false);
        shelf.localPosition = new Vector3(spot.x, floor, spot.z);
        shelf.localRotation = turn;
        var rack = new GameObject("Rack").transform;
        rack.SetParent(shelf, false);

        // Our Blender rack; plain box colliders for its boards and posts.
        const float W = 0.64f, D = 0.3f, T = 0.02f, Post = 0.03f;
        InstantiateModel("Parts Rack", rack).name = "Model";
        foreach (float top in new[] { 0.09f, ShelfLow, ShelfHigh })
            ColliderBox(rack, $"Board {top:0.00}", new Vector3(0, top - T / 2, 0), new Vector3(W, T, D)).sharedMaterial = PartPhysics();
        for (int i = 0; i < 4; i++)
        {
            float x = (i % 2 == 0 ? -1 : 1) * (W / 2 - Post / 2), z = (i < 2 ? -1 : 1) * (D / 2 - Post / 2), h = i < 2 ? 1.02f : 1.10f;
            ColliderBox(rack, $"Post {i + 1}", new Vector3(x, h / 2, z), new Vector3(Post, h, Post));
        }

        // Where the shelf parts may lie: from 4 cm under the low board up (a part on the floor goes back).
        var area = new GameObject("Shelf Area").transform;
        area.SetParent(shelf, false);
        area.localPosition = new Vector3(0, ShelfLow, 0);

        var parts = new List<PCPart>();
        Vector3 On(float top, float x, float z) => shelf.localPosition + turn * new Vector3(x, top, z) - Vector3.up * MatTop;
        var front = new Vector3(0, 0, -D / 2);

        // CPUs: the team's model, like the build's CPU.
        var cpuSize = LocalBounds(root, cpuPort.gameObject).size;
        PCPart Cpu(string name, string fullName, string specs, string functions, string connections, string incompatible, float x)
        {
            var go = NewPart(root, name);
            var model = InstantiateTeam("CPU", go.transform);
            model.transform.localScale = Vector3.one * Mathf.Min(cpuSize.x, cpuSize.z) * 0.92f;
            var p = Finish(go, new[] { cpuSocket }, new[] { cpuPort }, 0.04f, 25f, "CPU", fullName, "Arvex", specs, functions, connections,
                "", On(ShelfHigh, x, -0.02f), turn);
            p.incompatible = incompatible;
            Label(rack, fullName.Replace("Arvex ", ""), new Vector3(x, ShelfHigh, 0) + front);
            return p;
        }
        parts.Add(Cpu("CPU Kyron 7 5800X", "Arvex Kyron 7 5800X",
            "8 cores / 16 threads\n3.8 GHz base, up to 4.7 GHz boost\nSocket AX4, 105 W",
            "A faster CPU with two more cores: better for games, video and many programs at once.",
            "Fits the AX4 socket on this board. Match the gold corners.", null, -0.22f));
        parts.Add(Cpu("CPU Kyron 7 7700X", "Arvex Kyron 7 7700X",
            "8 cores / 16 threads\n4.5 GHz base, up to 5.4 GHz boost\nSocket AX5, 105 W, DDR5 only",
            "A newer, faster CPU for the next generation of boards.",
            "Needs a board with the AX5 socket and DDR5 memory. This board has AX4 and DDR4.",
            "Does not fit: this CPU is socket AX5, the board is AX4.", -0.1f));

        // RAM: the team's DDR stick with a heat spreader, so the kinds tell apart.
        PCPart Ram(string name, string fullName, string specs, string incompatible, string spreader, float top, float x, float labelX)
        {
            var go = NewPart(root, name);
            var model = InstantiateTeam("DDR", go.transform);
            model.transform.localScale = Vector3.one * 0.1f;
            InstantiateModel(spreader, go.transform).name = "Heat Spreader";   // our Blender model, in the stick's space
            var p = Finish(go, dimmSockets, dimms, 0.05f, 30f, "RAM", fullName, "Crestline Memory", specs,
                "Memory holds the programs and data the CPU is working on right now. It is cleared when the PC turns off.",
                incompatible == null ? "Goes into a DDR4 DIMM slot, gold contacts down." : "Needs a DDR5 board. DDR4 slots have the notch in another place.",
                "", On(top, x, 0f), turn);   // long side front to back
            p.incompatible = incompatible;
            if (!float.IsNaN(labelX)) Label(rack, fullName.Replace("Crestline ", ""), new Vector3(labelX, top, 0) + front);
            return p;
        }
        parts.Add(Ram("RAM DDR5-6000", "Crestline 32GB DDR5-6000", "32 GB DDR5\n6000 MT/s, CL30\n288-pin DIMM, 1.35 V",
            "Does not fit: DDR5 is notched differently from the board's DDR4 slots.", "RAM Spreader DDR5", ShelfHigh, 0.1f, 0.1f));
        for (int i = 0; i < 2; i++)
            parts.Add(Ram($"RAM DDR4-3600 {i + 1}", "Crestline 16GB DDR4-3600", "16 GB DDR4\n3600 MT/s, CL18\n288-pin DIMM, 1.35 V",
                null, "RAM Spreader DDR4", ShelfLow, -0.25f + i * 0.07f, i == 0 ? -0.215f : float.NaN));   // one label for the pair

        // Bigger graphics card: our longer three-fan model, lying flat.
        var gpu = NewPart(root, "GPU NX 4070");
        InstantiateModel("GPU Large", gpu.transform);
        var big = Finish(gpu, new[] { gpuSocket }, new[] { pcie }, 0.06f, 30f, "GPU", "Novix VForce NX 4070 12GB", "Novix (board partner card)",
            "12 GB GDDR6X\nPCIe 4.0 x16\n200 W, one 8-pin power plug, 28.5 cm long",
            "A faster graphics card with three fans, for higher settings and resolutions.",
            "Plugs into the top PCIe x16 slot. Needs 8-pin power; the 650 W PSU is enough.",
            "", On(ShelfLow, 0.12f, -0.02f), turn * Quaternion.Euler(90, 0, 0));
        big.GetComponent<Rigidbody>().mass = 1.5f;
        Label(rack, "VForce NX 4070", new Vector3(0.12f, ShelfLow, 0) + front);
        parts.Add(big);

        foreach (var p in parts)
        {
            p.isAlternative = true;
            p.restAreas = new[] { area };
            p.preview = RenderPreview(p.gameObject);
        }
        // The cards' ports take plugs only while the card is in (one card lies on the shelf or mat).
        var gpuMain = System.Array.Find(controller.parts, p => p.partName == "GPU");
        if (gpuMain != null) gpuMain.portsNeedInstall = true;
        big.portsNeedInstall = true;

        controller.alternatives = parts.ToArray();
        assembly.alternatives = parts.ToArray();
        var leisure = shelf.gameObject.AddComponent<LeisureShelf>();
        leisure.rack = rack.gameObject;
        leisure.parts = parts.ToArray();
        rack.gameObject.SetActive(false);
        foreach (var p in parts) p.gameObject.SetActive(false);
    }

    // An invisible box collider (the rack's boards and posts).
    static BoxCollider ColliderBox(Transform parent, string name, Vector3 center, Vector3 size)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = center;
        var box = go.AddComponent<BoxCollider>();
        box.size = size;
        return box;
    }

    // A small name card on the board's front edge.
    static void Label(Transform rack, string text, Vector3 at)
    {
        var label = new GameObject("Label " + text).AddComponent<TextMeshPro>();
        label.transform.SetParent(rack, false);
        label.transform.localPosition = at + new Vector3(0, -0.011f, -0.001f);
        label.rectTransform.sizeDelta = new Vector2(0.14f, 0.02f);
        label.text = text;
        label.fontSize = 0.12f;
        label.textWrappingMode = TextWrappingModes.NoWrap;
        label.alignment = TextAlignmentOptions.Center;
        label.color = new Color(0.95f, 0.95f, 0.92f);
    }
}
