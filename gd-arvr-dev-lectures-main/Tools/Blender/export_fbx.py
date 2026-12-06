"""Builds part models with pc_part_models.py and exports them as FBX to Assets/Models/PCBuilder.
No Blender UI or MCP needed. From the project folder:

    blender --background --factory-startup --python Tools/Blender/export_fbx.py -- "CPU Cooler" Screw

With no names after "--" every part is exported. The settings match the earlier exports
(axes baked in, so the FBX root has no rotation or scale).
"""
import bpy, os, sys

here = os.path.dirname(os.path.abspath(__file__))
out = os.path.normpath(os.path.join(here, "..", "..", "Assets", "Models", "PCBuilder"))
g = {"__name__": "pc_part_models"}
exec(open(os.path.join(here, "pc_part_models.py"), encoding="utf-8").read(), g)

parts = {"Case": "build_case", "PSU": "build_psu", "Case Fan": "build_case_fan", "Thermal Paste": "build_thermal_paste",
         "Screwdriver": "build_screwdriver", "Screw": "build_screw", "CPU Cooler": "build_cpu_cooler",
         "GPU": "build_gpu", "GPU Large": "build_gpu_large", "SSD": "build_ssd", "Phone": "build_phone",
         "Monitor": "build_monitor", "HDMI Plug": "build_hdmi_plug", "ATX Plug": "build_atx_plug", "8-pin Plug": "build_eight_pin_plug",
         "Power Plug": "build_power_plug", "EPS Header": "build_eps_header", "Power Strip": "build_power_strip", "USB Stick": "build_usb_stick",
         "Office Chair": "build_office_chair", "Door": "build_door", "Window": "build_window",
         "Parts Rack": "build_parts_rack", "RAM Spreader DDR4": "build_ram_spreader_ddr4", "RAM Spreader DDR5": "build_ram_spreader_ddr5",
         "Cleaning Cloth": "build_cleaning_cloth", "Motherboard Detail": "build_motherboard_detail"}
names = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else list(parts)
for name in names:
    g[parts[name]]()
    root = bpy.data.objects[name]
    bpy.ops.object.select_all(action="DESELECT")
    for o in [root] + list(root.children):
        o.hide_set(False)
        o.select_set(True)
    bpy.context.view_layer.objects.active = root
    bpy.ops.export_scene.fbx(filepath=os.path.join(out, name + ".fbx"), use_selection=True,
                             apply_scale_options="FBX_SCALE_ALL", bake_space_transform=True)
    print("EXPORTED", name)
