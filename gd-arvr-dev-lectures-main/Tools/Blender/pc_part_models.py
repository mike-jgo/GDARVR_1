"""Builds the VR PC Builder part models in Blender (5.x): case, PSU, case fan, thermal paste,
screwdriver, screw, CPU cooler, GPU, SSD, phone, monitor, HDMI plug, power plugs, CPU power header, power strip
USB stick and cleaning cloth, plus the room's office chair, door and window.
Real-world metres, each model in its own collection under an empty
named after the part, centred on the origin.

Export with Tools/Blender/export_fbx.py (headless Blender, writes Assets/Models/PCBuilder/<Part>.fbx).
In Unity run VR PC Builder > Build Part Models, which turns each model 180 degrees about y to match
our part conventions (front -z, up +y).

Blender axes used here: x across, y front (-y) to back (+y), z up.
"""
import bpy, bmesh, math
from mathutils import Vector, Matrix, Euler


# ---------- helpers ----------

def coll(name):
    c = bpy.data.collections.get(name)
    if c is None:
        c = bpy.data.collections.new(name)
        bpy.context.scene.collection.children.link(c)
    return c

def clear_coll(name):
    c = bpy.data.collections.get(name)
    if c is None: return
    for o in list(c.objects):
        bpy.data.objects.remove(o, do_unlink=True)

def mat(name, rgb, metal=0.0, rough=0.5, emit=0.0):
    m = bpy.data.materials.get(name) or bpy.data.materials.new(name)
    m.use_nodes = True
    b = m.node_tree.nodes.get("Principled BSDF")
    b.inputs["Base Color"].default_value = (*rgb, 1)
    b.inputs["Metallic"].default_value = metal
    b.inputs["Roughness"].default_value = rough
    if emit > 0:
        b.inputs["Emission Color"].default_value = (*rgb, 1)
        b.inputs["Emission Strength"].default_value = emit
    m.diffuse_color = (*rgb, 1)
    return m

def _obj(name, bm, m, c, loc=(0,0,0), rot=(0,0,0)):
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me); bm.free()
    if m is not None: me.materials.append(m)
    o = bpy.data.objects.new(name, me)
    c.objects.link(o)
    o.location = loc
    o.rotation_euler = Euler([math.radians(a) for a in rot])
    return o

def _axis(axis):
    return {"z": Matrix.Identity(4), "x": Matrix.Rotation(math.radians(90), 4, "Y"), "y": Matrix.Rotation(math.radians(-90), 4, "X")}[axis]

def _add_box(bm, loc, size, rot=(0,0,0)):
    r = bmesh.ops.create_cube(bm, size=1.0)
    M = Matrix.Translation(Vector(loc)) @ Euler([math.radians(a) for a in rot]).to_matrix().to_4x4() @ Matrix.Diagonal((*size, 1))
    bmesh.ops.transform(bm, matrix=M, verts=r["verts"])

def _add_cyl(bm, loc, r, depth, axis="z", seg=24, r2=None, rot=None):
    res = bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=seg, radius1=r, radius2=r if r2 is None else r2, depth=depth)
    R = _axis(axis)
    if rot is not None: R = Euler([math.radians(a) for a in rot]).to_matrix().to_4x4() @ R
    bmesh.ops.transform(bm, matrix=Matrix.Translation(Vector(loc)) @ R, verts=res["verts"])

def box(name, loc, size, m, c, rot=(0,0,0)):
    bm = bmesh.new(); _add_box(bm, (0,0,0), size)
    return _obj(name, bm, m, c, loc, rot)

def boxes(name, items, m, c):
    bm = bmesh.new()
    for it in items: _add_box(bm, *it)
    return _obj(name, bm, m, c)

def cyl(name, loc, r, depth, m, c, axis="z", seg=24, r2=None):
    bm = bmesh.new(); _add_cyl(bm, (0,0,0), r, depth, axis, seg, r2)
    return _obj(name, bm, m, c, loc)

def cyls(name, items, m, c):
    bm = bmesh.new()
    for it in items: _add_cyl(bm, *it)
    return _obj(name, bm, m, c)

def bake(o):
    dg = bpy.context.evaluated_depsgraph_get()
    me = bpy.data.meshes.new_from_object(o.evaluated_get(dg))
    old = o.data
    o.modifiers.clear()
    o.data = me
    bpy.data.meshes.remove(old)

def cut(o, cutter, solver="EXACT"):
    md = o.modifiers.new("cut", "BOOLEAN"); md.operation = "DIFFERENCE"; md.solver = solver; md.object = cutter
    bake(o)
    bpy.data.objects.remove(cutter, do_unlink=True)

def cut_mat(o, cutter, m):
    """Boolean cut whose new faces take the material m (e.g. rubber grooves)."""
    cutter.data.materials.append(m)
    md = o.modifiers.new("cut", "BOOLEAN"); md.operation = "DIFFERENCE"; md.solver = "EXACT"; md.object = cutter
    md.material_mode = "TRANSFER"
    bake(o)
    bpy.data.objects.remove(cutter, do_unlink=True)

def bevel(o, width, seg=2, angle=40):
    md = o.modifiers.new("bevel", "BEVEL"); md.width = width; md.segments = seg
    md.limit_method = "ANGLE"; md.angle_limit = math.radians(angle); md.harden_normals = False
    bake(o)
    for p in o.data.polygons: p.use_smooth = False

def smooth(o, angle=35):
    for p in o.data.polygons: p.use_smooth = True
    try:
        o.data.set_sharp_from_angle(angle=math.radians(angle))
    except Exception: pass

def join(name, objs, c):
    """Merges objects into one mesh, keeping each one's material."""
    objs = [o for o in objs if o is not None]
    bpy.context.view_layer.update()    # new objects' matrix_world is stale until the next update
    bm = bmesh.new(); mats = []
    me = bpy.data.meshes.new(name)
    for o in objs:
        tmp = o.data.copy(); tmp.transform(o.matrix_world)
        offset = len(mats)
        mats.extend(o.data.materials)
        for p in tmp.polygons: p.material_index += offset
        bm.from_mesh(tmp); bpy.data.meshes.remove(tmp)
    bm.to_mesh(me); bm.free()
    uniq, remap = [], []
    for mm in mats:
        if mm not in uniq: uniq.append(mm)
        remap.append(uniq.index(mm))
    for mm in uniq: me.materials.append(mm)
    for p in me.polygons: p.material_index = remap[p.material_index] if p.material_index < len(remap) else 0
    for o in objs: bpy.data.objects.remove(o, do_unlink=True)
    o = bpy.data.objects.new(name, me); c.objects.link(o)
    return o

def pivot(name, objs, centre, c):
    """Merges objects into one mesh whose origin sits at centre (a fan rotor, a switch), so Unity can
    turn it in place."""
    o = join(name, objs, c)
    o.data.transform(Matrix.Translation(-Vector(centre)))
    o.location = centre
    return o

def parent_all(root_name, objs, c):
    e = bpy.data.objects.new(root_name, None); c.objects.link(e)
    for o in objs: o.parent = e
    return e

def torus(name, loc, R, r, m, c, axis="z", seg=48, rseg=8):
    bm = bmesh.new()
    rings = []
    for i in range(seg):
        a = 2 * math.pi * i / seg
        rings.append([bm.verts.new(Vector(((R + r * math.cos(b)) * math.cos(a), (R + r * math.cos(b)) * math.sin(a), r * math.sin(b))))
                      for b in (2 * math.pi * j / rseg for j in range(rseg))])
    for i in range(seg):
        for j in range(rseg):
            bm.faces.new((rings[i][j], rings[i][(j + 1) % rseg], rings[(i + 1) % seg][(j + 1) % rseg], rings[(i + 1) % seg][j]))
    bmesh.ops.transform(bm, matrix=_axis(axis), verts=bm.verts)
    return _obj(name, bm, m, c, loc)

def text(name, body, loc, rot, size, m, c, align="CENTER", extrude=0.0002):
    """Text as a mesh; reads along +x, facing +z before rotation."""
    cu = bpy.data.curves.new(name, "FONT")
    cu.body = body; cu.size = size; cu.align_x = align; cu.align_y = "CENTER"; cu.extrude = extrude
    o = bpy.data.objects.new(name, cu); c.objects.link(o)
    o.location = loc; o.rotation_euler = Euler([math.radians(a) for a in rot])
    dg = bpy.context.evaluated_depsgraph_get()
    me = bpy.data.meshes.new_from_object(o.evaluated_get(dg))
    mw = o.matrix_world.copy()
    bpy.data.objects.remove(o, do_unlink=True); bpy.data.curves.remove(cu)
    me.materials.clear(); me.materials.append(m)
    o2 = bpy.data.objects.new(name, me); c.objects.link(o2); o2.matrix_world = mw
    return o2

def blades(name, n, r_in, r_out, chord, pitch, z, m, c, axis="z", sweep=18):
    """n swept, pitched fan blades round the axis, widening towards the tip."""
    bm = bmesh.new()
    for i in range(n):
        base = 360.0 * i / n
        steps = 5
        verts = []
        for s in range(steps + 1):
            f = s / steps
            rr = r_in + (r_out - r_in) * f
            ang = math.radians(base + sweep * f)
            half = chord * (0.75 + 0.5 * f) / 2
            tx, ty = -math.sin(ang), math.cos(ang)
            cx, cy = rr * math.cos(ang), rr * math.sin(ang)
            dz = math.sin(math.radians(pitch)) * half
            k = math.cos(math.radians(pitch)) * half
            verts.append((Vector((cx - tx * k, cy - ty * k, z - dz)), Vector((cx + tx * k, cy + ty * k, z + dz))))
        th = 0.0007
        vs = [[bm.verts.new(a + Vector((0,0,-th))), bm.verts.new(b + Vector((0,0,-th))), bm.verts.new(b + Vector((0,0,th))), bm.verts.new(a + Vector((0,0,th)))] for a, b in verts]
        for s in range(steps):
            for q in range(4):
                bm.faces.new((vs[s][q], vs[s][(q+1)%4], vs[s+1][(q+1)%4], vs[s+1][q]))
        bm.faces.new(list(reversed(vs[0]))); bm.faces.new(vs[-1])
    bmesh.ops.transform(bm, matrix=_axis(axis), verts=bm.verts)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return _obj(name, bm, m, c)

def lathe(name, profile, m, c, seg=40, axis="y"):
    """Solid of revolution from (radius, height) points, spun round the height axis."""
    bm = bmesh.new()
    vs = [bm.verts.new((r, 0, y)) for r, y in profile]
    es = [bm.edges.new((vs[i], vs[i+1])) for i in range(len(vs) - 1)]
    bmesh.ops.spin(bm, geom=vs + es, angle=2 * math.pi, steps=seg, axis=(0, 0, 1), cent=(0, 0, 0))
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-6)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bmesh.ops.transform(bm, matrix={"z": Matrix.Identity(4), "y": Matrix.Rotation(math.radians(-90), 4, "X"), "x": Matrix.Rotation(math.radians(90), 4, "Y")}[axis], verts=bm.verts)
    return _obj(name, bm, m, c)


# ---------- models ----------

def build_case():
    """ATX mid-tower 210 x 450 x 450 mm, left side (-x) open, motherboard tray on +x.
    Panels stay separate objects named "Panel ..." so Unity can give them colliders."""
    clear_coll("Case"); c = coll("Case")
    steel = mat("Case Steel", (0.03,0.03,0.035), metal=0.6, rough=0.45)
    inside = mat("Case Inside", (0.05,0.05,0.055), metal=0.5, rough=0.55)
    front_m = mat("Case Front", (0.02,0.02,0.022), metal=0.1, rough=0.6)
    black = mat("Black", (0.005,0.005,0.005), rough=0.8)
    brass = mat("Brass", (0.75,0.55,0.2), metal=1.0, rough=0.3)
    silver = mat("Silver", (0.6,0.62,0.65), metal=1.0, rough=0.35)
    led = mat("Power LED", (0.02,0.05,0.06), rough=0.3)    # off; Unity lights it when the PC is on
    w, d, h, t = 0.21, 0.45, 0.45, 0.005
    # The team's 300 x 200 mm motherboard stands with its long side vertical, I/O edge against the
    # back panel: board centre y 0.1145, z 0.035 (PCCaseBench.cs uses the same numbers).
    by, bz = 0.1145, 0.035
    parts = []
    tray = box("Panel Tray", (w/2 - t/2, 0, 0), (t, d, h), inside, c)
    cut(tray, boxes("cut", [((w/2 - t/2, -d/2 + 0.115, z), (t*3, 0.018, 0.07)) for z in (0.12, 0.0, -0.12)], None, c))
    cut(tray, boxes("cut", [((w/2 - t/2, by + 0.004, bz + 0.08), (t*3, 0.1, 0.11))], None, c))       # CPU cooler cut-out
    bevel(tray, 0.0015)
    parts.append(tray)
    top = box("Panel Top", (0, 0, h/2 - t/2), (w, d, t), steel, c); bevel(top, 0.002); parts.append(top)
    bottom = box("Panel Bottom", (0, 0, -h/2 + t/2), (w, d, t), steel, c); bevel(bottom, 0.002); parts.append(bottom)
    front = box("Panel Front", (0, -d/2 + 0.012, 0), (w, 0.024, h), front_m, c)
    cut(front, boxes("cut", [((0, -d/2 + 0.012, -0.175 + i * 0.027), (w - 0.05, 0.05, 0.01)) for i in range(14)], None, c))
    bevel(front, 0.004, seg=3)
    parts.append(front)
    parts.append(box("Front Filter", (0, -d/2 + 0.026, 0), (w - 0.03, 0.002, h - 0.04), black, c))
    back = box("Panel Back", (0, d/2 - t/2, 0), (w, t, h), steel, c)
    # I/O cut-out for the board's 21 cm I/O strip; expansion slots lined up with the graphics card's
    # bracket (top slot, z 0.009).
    io_x, io_z = 0.08, bz + 0.0395
    slot_x, slot_z = 0.0095, bz - 0.026     # top slot centred on the GPU bracket, so its ports show
    cuts = [((io_x, d/2 - t/2, io_z), (0.028, 0.03, 0.22))]
    cuts += [((slot_x, d/2 - t/2, slot_z - i * 0.0203), (0.11, 0.03, 0.016)) for i in range(6)]
    cuts += [((0.0, d/2 - t/2, -h/2 + t + 0.046), (0.152, 0.03, 0.088))]
    cut(back, boxes("cut", cuts, None, c))
    fx, fz, fr = -0.035, 0.145, 0.054
    hexes = []
    for i in range(-6, 7):
        for j in range(-6, 7):
            x = fx + i * 0.0105 + (j % 2) * 0.00525
            z = fz + j * 0.0091
            if (x - fx) ** 2 + (z - fz) ** 2 < (fr - 0.005) ** 2:
                hexes.append(((x, d/2 - t/2, z), 0.0045, 0.03, "y", 6))
    cut(back, cyls("cut", hexes, None, c))
    bevel(back, 0.0015)
    parts.append(back)
    # The top slot's cover is already out: the graphics card's bracket takes its place.
    parts.append(boxes("Slot Covers", [((slot_x, d/2 - t - 0.001, slot_z - i * 0.0203), (0.116, 0.0012, 0.0195)) for i in range(1, 6)], silver, c))
    frame = box("IO Frame", (io_x, d/2 - t - 0.0008, io_z), (0.034, 0.001, 0.226), black, c)
    cut(frame, boxes("cut", [((io_x, d/2 - t - 0.0008, io_z), (0.028, 0.01, 0.22))], None, c))
    parts.append(frame)
    parts.append(boxes("Lips", [((-w/2 + 0.0008, 0, h/2 - t - 0.006), (0.0016, d - 0.03, 0.012)),
                                ((-w/2 + 0.0008, 0, -h/2 + t + 0.006), (0.0016, d - 0.03, 0.012)),
                                ((-w/2 + 0.0008, d/2 - t - 0.006, 0), (0.0016, 0.012, h - 0.02))], steel, c))
    tray_in = w/2 - t
    # Four standoffs under the board's corner holes, 12 mm in from its edges.
    st = [((tray_in - 0.003, by + yy, bz + zz), 0.0032, 0.006, "x", 6)
          for zz in (-0.138, 0.138) for yy in (-0.088, 0.088)]
    parts.append(cyls("Standoffs", st, brass, c))
    parts.append(cyls("Standoff Holes", [((tray_in - 0.0061, p[0][1], p[0][2]), 0.0013, 0.0004, "x", 8) for p in st], black, c))
    gr = boxes("Grommets", [((tray_in + 0.0012, -d/2 + 0.115, z), (0.003, 0.022, 0.074)) for z in (0.12, 0.0, -0.12)], black, c)
    cut(gr, boxes("cut", [((tray_in + 0.0012, -d/2 + 0.115, z), (0.01, 0.014, 0.066)) for z in (0.12, 0.0, -0.12)], None, c))
    bevel(gr, 0.001)
    parts.append(gr)
    parts.append(boxes("PSU Rails", [((sx * 0.06, d/2 - 0.09, -h/2 + t + 0.003), (0.012, 0.15, 0.006)) for sx in (-1, 1)], black, c))
    parts.append(cyls("Feet", [((sx * (w/2 - 0.03), sy * (d/2 - 0.045), -h/2 - 0.006), 0.016, 0.012, "z", 20) for sx in (-1, 1) for sy in (-1, 1)], black, c))
    # Power button and LED stay separate objects: Unity presses the one and lights the other.
    button = pivot("Power Button", [cyl("Button", (-0.04, -d/2 + 0.035, h/2 + 0.0015), 0.009, 0.003, silver, c, seg=32)], (-0.04, -d/2 + 0.035, h/2 + 0.0015), c)
    power_led = pivot("Power LED", [cyl("LED", (-0.015, -d/2 + 0.035, h/2 + 0.0006), 0.0022, 0.0012, led, c, seg=16)], (-0.015, -d/2 + 0.035, h/2 + 0.0006), c)
    parts.append(boxes("USB Ports", [((0.012 + i * 0.022, -d/2 + 0.035, h/2 + 0.0004), (0.013, 0.006, 0.0008)) for i in range(2)], black, c))
    parts.append(cyls("Audio Jacks", [((0.068 + i * 0.012, -d/2 + 0.035, h/2 + 0.0004), 0.0025, 0.0008, "z", 16) for i in range(2)], black, c))
    panels = [o for o in parts if o.name.startswith("Panel")]
    details = join("Details", [o for o in parts if not o.name.startswith("Panel")], c)
    for p in panels + [details, button, power_led]: smooth(p)
    parent_all("Case", panels + [details, button, power_led], c)


def build_psu():
    """ATX PSU 150 x 140 x 86 mm: fan on top (+z), AC inlet at the back (-y), modular sockets at the front (+y)."""
    clear_coll("PSU"); c = coll("PSU")
    body_m = mat("PSU Body", (0.02,0.02,0.022), metal=0.3, rough=0.55)
    black = mat("Black", (0.005,0.005,0.005), rough=0.8)
    blade_m = mat("Fan Blade", (0.035,0.035,0.04), rough=0.5)
    silver = mat("Silver", (0.6,0.62,0.65), metal=1.0, rough=0.35)
    grille_m = mat("Grille", (0.25,0.26,0.28), metal=0.9, rough=0.4)
    sticker = mat("Sticker", (0.85,0.85,0.82), rough=0.7)
    gold = mat("Gold", (0.8,0.58,0.18), metal=1.0, rough=0.3)
    ink = mat("Ink", (0.01,0.01,0.01), rough=0.6)
    w, d, h = 0.15, 0.14, 0.086
    parts = []
    body = box("Body", (0,0,0), (w, d, h), body_m, c)
    cut(body, cyls("cut", [((0, 0, h/2), 0.058, 0.01, "z", 64)], None, c))
    hexes = []
    for i in range(12):
        for j in range(7):
            x = -0.068 + i * 0.0078 + (j % 2) * 0.0039
            z = -0.03 + j * 0.0068
            if x < 0.015: hexes.append(((x, -d/2, z), 0.0033, 0.006, "y", 6))
    cut(body, cyls("cut", hexes, None, c))
    cut(body, boxes("cut", [((0.045, -d/2, 0.006), (0.03, 0.02, 0.022)), ((0.045, -d/2, -0.024), (0.013, 0.01, 0.01))], None, c))
    bevel(body, 0.003, seg=3)
    parts.append(body)
    parts.append(cyl("Fan Well", (0, 0, h/2 - 0.012), 0.058, 0.002, black, c, seg=64))
    rotor = pivot("Rotor", [blades("Blades", 9, 0.02, 0.054, 0.024, 28, h/2 - 0.006, blade_m, c),
                            cyl("Hub", (0, 0, h/2 - 0.006), 0.02, 0.008, blade_m, c, seg=48),
                            cyl("Hub Sticker", (0, 0, h/2 - 0.0019), 0.015, 0.0003, gold, c, seg=48)], (0, 0, h/2 - 0.006), c)
    parts += [torus(f"Ring {i}", (0, 0, h/2 + 0.0012), R, 0.0009, grille_m, c, seg=64, rseg=6) for i, R in enumerate((0.016, 0.028, 0.04, 0.052, 0.0585))]
    for k in range(4):
        parts.append(box(f"Spoke {k}", (0, 0, h/2 + 0.0012), (0.117, 0.0016, 0.0016), grille_m, c, rot=(0, 0, 45 * k)))
    parts.append(cyls("Grille Screws", [((sx * 0.0565, sy * 0.0565, h/2 + 0.0004), 0.0028, 0.001, "z", 16) for sx in (-1,1) for sy in (-1,1)], silver, c))
    parts.append(box("Vent Backing", (-0.027, -d/2 + 0.004, -0.009), (0.09, 0.001, 0.055), black, c))
    parts.append(box("Inlet", (0.045, -d/2 + 0.004, 0.006), (0.03, 0.004, 0.022), black, c))
    parts.append(boxes("Inlet Pins", [((0.045 + dx, -d/2 + 0.0065, 0.004 + dz), (0.0015, 0.008, 0.004)) for dx, dz in ((-0.007, 0), (0.007, 0), (0, 0.006))], silver, c))
    # The rocker stays a separate object (origin at its pivot), so Unity can flip it: tipped to -z is off (O).
    sw = box("Rocker", (0.045, -d/2 + 0.002, -0.024), (0.012, 0.006, 0.009), black, c)
    sw.rotation_euler[0] = 0.25
    switch = pivot("Switch", [sw], (0.045, -d/2 + 0.002, -0.024), c)
    parts.append(text("Switch I", "I  O", (0.045, -d/2 - 0.0013, -0.0155), (90, 0, 0), 0.004, sticker, c))
    socks = [((-0.045, d/2, 0.016), (0.036, 0.006, 0.015))] + [((0.0 + i * 0.022, d/2, 0.016), (0.017, 0.006, 0.011)) for i in range(3)] \
          + [((-0.05 + i * 0.022, d/2, -0.014), (0.017, 0.006, 0.008)) for i in range(4)]
    parts.append(boxes("Sockets", socks, black, c))
    pins = []
    for (x, y, z), (sx, sy, sz) in socks:
        nx = max(2, int(sx / 0.0045))
        for i in range(nx):
            for j in range(2):
                pins.append(((x - sx/2 + sx * (i + 0.5) / nx, d/2 + 0.0031, z - sz/4 + j * sz/2), (0.0022, 0.0004, 0.0022)))
    parts.append(boxes("Socket Pins", pins, mat("Pin Holes", (0.06,0.06,0.07), rough=0.9), c))
    parts.append(text("Modular Text", "MODULAR", (0.05, d/2 + 0.0002, -0.014), (90, 0, 180), 0.006, gold, c))
    parts.append(box("Sticker", (w/2 + 0.0002, 0, 0), (0.0004, 0.11, 0.064), sticker, c))
    parts.append(box("Sticker Band", (w/2 + 0.0005, 0, 0.022), (0.0003, 0.11, 0.013), gold, c))
    parts.append(text("Watt", "650 W", (w/2 + 0.0006, 0, -0.002), (90, 0, 90), 0.016, ink, c))
    parts.append(text("Rating", "80 PLUS GOLD  -  ATX 3.1", (w/2 + 0.0006, 0, -0.019), (90, 0, 90), 0.0065, ink, c))
    model = join("PSU Mesh", parts, c)
    for o in (model, rotor, switch): smooth(o)
    parent_all("PSU", [model, rotor, switch], c)


def build_case_fan():
    """120 x 120 x 25 mm case fan, airflow along +y, sticker side at -y, 4-pin lead."""
    clear_coll("Case Fan"); c = coll("Case Fan")
    frame_m = mat("Fan Frame", (0.015,0.015,0.017), rough=0.6)
    blade_m = mat("Fan Blade", (0.035,0.035,0.04), rough=0.5)
    black = mat("Black", (0.005,0.005,0.005), rough=0.8)
    gold = mat("Gold", (0.8,0.58,0.18), metal=1.0, rough=0.3)
    s, dep = 0.12, 0.025
    parts = []
    fr = box("Frame", (0,0,0), (s, dep, s), frame_m, c)
    cut(fr, cyls("cut", [((0,0,0), 0.0585, 0.05, "y", 72)], None, c))
    cut(fr, cyls("cut", [((sx * 0.0525, 0, sz * 0.0525), 0.0022, 0.05, "y", 16) for sx in (-1,1) for sz in (-1,1)], None, c))
    cut(fr, boxes("cut", [((0, 0, sz * (s/2 - 0.001)), (0.08, 0.017, 0.006)) for sz in (-1,1)]
                        + [((sx * (s/2 - 0.001), 0, 0), (0.006, 0.017, 0.08)) for sx in (-1,1)], None, c))
    bevel(fr, 0.0012, seg=2)
    parts.append(fr)
    rotor = pivot("Rotor", [blades("Blades", 7, 0.021, 0.056, 0.032, 34, 0, blade_m, c, axis="y", sweep=24),
                            cyl("Hub", (0, 0, 0), 0.021, 0.02, blade_m, c, axis="y", seg=48),
                            cyl("Hub Sticker", (0, -0.0101, 0), 0.016, 0.0003, gold, c, axis="y", seg=48)], (0, 0, 0), c)
    for k in range(3):
        a = math.radians(90 + k * 120)
        parts.append(box(f"Strut {k}", (math.cos(a) * 0.04, dep/2 - 0.002, math.sin(a) * 0.04), (0.04, 0.003, 0.0035), frame_m, c, rot=(0, -math.degrees(a), 0)))
    parts.append(cyl("Motor Plate", (0, dep/2 - 0.002, 0), 0.02, 0.003, frame_m, c, axis="y", seg=48))
    parts.append(cyl("Lead", (0.05, dep/2 - 0.004, -0.075), 0.0016, 0.03, black, c, axis="z", seg=10))
    plug = box("Plug", (0.05, dep/2 - 0.004, -0.094), (0.011, 0.006, 0.009), black, c)
    bevel(plug, 0.0008)
    parts.append(plug)
    fan = join("Case Fan Mesh", parts, c); smooth(fan); smooth(rotor)
    parent_all("Case Fan", [fan, rotor], c)


def build_thermal_paste():
    """Thermal paste syringe, about 10 cm, nozzle and cap along +y."""
    clear_coll("Thermal Paste"); c = coll("Thermal Paste")
    barrel_m = mat("Syringe Barrel", (0.8,0.82,0.85), rough=0.25)
    label_m = mat("Paste Label", (0.05,0.25,0.7), rough=0.45)
    paste_m = mat("Paste", (0.45,0.46,0.48), metal=0.3, rough=0.5)
    cap_m = mat("Paste Cap", (0.04,0.04,0.045), rough=0.6)
    white = mat("Sticker", (0.85,0.85,0.82), rough=0.7)
    parts = []
    parts.append(lathe("Barrel", [(0, -0.03), (0.0062, -0.03), (0.0062, 0.029), (0.0056, 0.033), (0.0022, 0.036), (0.0018, 0.043), (0, 0.043)], barrel_m, c))
    parts.append(lathe("Label", [(0.00635, -0.017), (0.00635, 0.022)], label_m, c))
    parts.append(lathe("Paste Window", [(0.00632, 0.022), (0.00632, 0.0285)], paste_m, c))
    parts.append(lathe("Plunger", [(0, -0.058), (0.0074, -0.058), (0.0076, -0.0565), (0.0074, -0.055), (0.0028, -0.0548), (0.0028, -0.031), (0, -0.031)], barrel_m, c))
    fl = box("Flange", (0, -0.0305, 0), (0.026, 0.0025, 0.012), barrel_m, c); bevel(fl, 0.002, seg=3); parts.append(fl)
    parts.append(lathe("Cap", [(0, 0.033), (0.0039, 0.033), (0.0039, 0.046), (0.0033, 0.047), (0, 0.047)], cap_m, c, seg=24))
    parts.append(text("Paste Text", "THERMAL PASTE", (0, 0.0025, 0.00645), (0, 0, 90), 0.0035, white, c))
    parts.append(text("Paste Spec", "4 g  8.5 W/mK", (0.0034, 0.0025, 0.0055), (0, 30, 90), 0.0022, white, c))
    paste = join("Thermal Paste Mesh", parts, c); smooth(paste, 50)
    parent_all("Thermal Paste", [paste], c)


def build_screwdriver():
    """Phillips #2 screwdriver, about 22 cm, tip along +y; fluted handle with rubber grooves."""
    clear_coll("Screwdriver"); c = coll("Screwdriver")
    handle_m = mat("Screwdriver Handle", (0.8,0.18,0.05), rough=0.4)
    grip_m = mat("Screwdriver Grip", (0.02,0.02,0.022), rough=0.85)
    steel = mat("Silver", (0.6,0.62,0.65), metal=1.0, rough=0.35)
    parts = []
    hd = lathe("Handle", [(0, -0.112), (0.006, -0.1115), (0.011, -0.109), (0.0145, -0.103), (0.016, -0.094), (0.0162, -0.07), (0.0155, -0.045),
                          (0.0148, -0.028), (0.0135, -0.016), (0.011, -0.008), (0.0085, -0.004), (0.0085, 0.0), (0, 0.0)], handle_m, c, seg=48)
    cut_mat(hd, cyls("cut", [((math.cos(math.radians(a)) * 0.0185, -0.058, math.sin(math.radians(a)) * 0.0185), 0.0045, 0.07, "y", 16) for a in range(0, 360, 60)], None, c), grip_m)
    parts.append(hd)
    parts.append(lathe("Ferrule", [(0, -0.001), (0.0055, -0.001), (0.0055, 0.008), (0.0035, 0.011), (0, 0.011)], steel, c, seg=24))
    shaft = lathe("Shaft", [(0, 0.01), (0.0031, 0.01), (0.0031, 0.1), (0.0028, 0.103), (0.0012, 0.11), (0.0003, 0.1115), (0, 0.1115)], steel, c, seg=24)
    cut(shaft, cyls("cut", [((math.cos(math.radians(a)) * 0.0024, 0.108, math.sin(math.radians(a)) * 0.0024), 0.0011, 0.009, "y", 10) for a in (45, 135, 225, 315)], None, c))
    parts.append(shaft)
    sd = join("Screwdriver Mesh", parts, c); smooth(sd, 40)
    parent_all("Screwdriver", [sd], c)


def build_screw():
    """Phillips pan-head case screw: 8 mm head on +z, 6 mm thread down -z, origin under the head."""
    clear_coll("Screw"); c = coll("Screw")
    steel = mat("Silver", (0.6,0.62,0.65), metal=1.0, rough=0.35)
    head = lathe("Head", [(0, 0), (0.004, 0), (0.004, 0.0012), (0.0034, 0.0024), (0.002, 0.003), (0, 0.003)], steel, c, seg=32, axis="z")
    for size in ((0.0048, 0.0011, 0.0024), (0.0011, 0.0048, 0.0024)):    # one cut per slot: both at once fails
        cut(head, box("cut", (0, 0, 0.003), size, None, c))
    thread = cyl("Thread", (0, 0, -0.003), 0.0017, 0.006, steel, c, seg=16)
    ridges = [torus(f"Ridge {i}", (0, 0, -0.0008 - i * 0.001), 0.0017, 0.00035, steel, c, seg=16, rseg=6) for i in range(5)]
    screw = join("Screw Mesh", [head, thread] + ridges, c); smooth(screw, 40)
    parent_all("Screw", [screw], c)


def build_cpu_cooler():
    """Low-profile stock CPU cooler, 76 x 76 x 52 mm (clears the DIMM slots and the CPU power header
    beside the socket): copper contact on the bottom (z 0), radial aluminium fins, 70 mm fan in a
    shroud on top, four spring-loaded screws at the corners."""
    clear_coll("CPU Cooler"); c = coll("CPU Cooler")
    alu = mat("Heatsink", (0.55,0.56,0.58), metal=1.0, rough=0.35)
    copper = mat("Copper", (0.75,0.4,0.25), metal=1.0, rough=0.3)
    shroud_m = mat("Cooler Shroud", (0.025,0.025,0.028), rough=0.5)
    blade_m = mat("Fan Blade", (0.035,0.035,0.04), rough=0.5)
    silver = mat("Silver", (0.6,0.62,0.65), metal=1.0, rough=0.35)
    accent = mat("GPU Accent", (0.45,0.47,0.5), metal=1.0, rough=0.3)
    black = mat("Black", (0.005,0.005,0.005), rough=0.8)
    parts = []
    parts.append(cyl("Contact", (0, 0, 0.001), 0.016, 0.002, copper, c, seg=48))
    parts.append(cyl("Core", (0, 0, 0.021), 0.016, 0.038, alu, c, seg=48))
    fins = []
    for i in range(48):
        a = math.radians(360.0 * i / 48)
        fins.append(((0.0245 * math.cos(a), 0.0245 * math.sin(a), 0.021), (0.028, 0.0009, 0.034), (0, 0, math.degrees(a))))
    parts.append(boxes("Fins", fins, alu, c))
    sh = box("Shroud", (0, 0, 0.046), (0.076, 0.076, 0.012), shroud_m, c)
    cut(sh, cyls("cut", [((0, 0, 0.046), 0.0345, 0.03, "z", 72)], None, c))
    bevel(sh, 0.003, seg=3)
    parts.append(sh)
    parts.append(boxes("Corner Posts", [((sx * 0.0305, sy * 0.0305, 0.021), (0.01, 0.01, 0.038)) for sx in (-1, 1) for sy in (-1, 1)], shroud_m, c))
    parts.append(torus("Fan Ring", (0, 0, 0.0515), 0.0348, 0.0011, accent, c, seg=72, rseg=8))
    rotor = pivot("Rotor", [blades("Fan", 7, 0.0145, 0.0333, 0.02, 28, 0.046, blade_m, c, sweep=30),
                            cyl("Hub", (0, 0, 0.046), 0.0145, 0.011, blade_m, c, seg=48),
                            cyl("Hub Cap", (0, 0, 0.0516), 0.0115, 0.0004, accent, c, seg=48)], (0, 0, 0.046), c)
    parts.append(cyls("Spring Screws", [((sx * 0.0305, sy * 0.0305, 0.0535), 0.0036, 0.003, "z", 24) for sx in (-1, 1) for sy in (-1, 1)], silver, c))
    parts.append(box("Fan Lead", (0.035, -0.016, 0.046), (0.004, 0.004, 0.003), black, c))
    cooler = join("CPU Cooler Mesh", parts, c); smooth(cooler); smooth(rotor)
    parent_all("CPU Cooler", [cooler, rotor], c)


def build_gpu(name="GPU", L=0.215, fans=((-0.047, 0), (0.055, 0)), shroud_rgb=(0.03,0.032,0.035), accent_rgb=(0.45,0.47,0.5)):
    """Dual-fan graphics card: length along x (bracket at -x), gold fingers at -z, fans face -y.
    The fingers' centre sits on the card's centre line (x 0.0015), 10.8 cm from the bracket like a real card.
    A longer card (build_gpu_large) grows away from the bracket; bracket, ports, fingers and power
    socket stay where they are, so the same sockets fit both."""
    clear_coll(name); c = coll(name)
    prefix = "GPU" if name == "GPU" else name
    shroud_m = mat(f"{prefix} Shroud", shroud_rgb, metal=0.4, rough=0.45)
    accent = mat(f"{prefix} Accent", accent_rgb, metal=1.0, rough=0.3)
    pcb_m = mat("PCB", (0.01,0.02,0.015), rough=0.6)
    fin_m = mat("Heatsink", (0.55,0.56,0.58), metal=1.0, rough=0.35)
    blade_m = mat("Fan Blade", (0.035,0.035,0.04), rough=0.5)
    black = mat("Black", (0.005,0.005,0.005), rough=0.8)
    gold = mat("Gold", (0.8,0.58,0.18), metal=1.0, rough=0.3)
    silver = mat("Silver", (0.6,0.62,0.65), metal=1.0, rough=0.35)
    back_m = mat("Backplate", (0.06,0.062,0.068), metal=0.8, rough=0.4)
    parts = []
    H = 0.1
    x0 = -0.105 + L / 2
    sh = box("Shroud", (x0, -0.011, 0.002), (L, 0.022, H), shroud_m, c)
    cut(sh, cyls("cut", [((fx, -0.011, fz), 0.0445, 0.05, "y", 72) for fx, fz in fans], None, c))
    cut(sh, boxes("cut", [((x0, -0.0005, 0.002), (L - 0.008, 0.02, H - 0.008))], None, c))
    bevel(sh, 0.003, seg=3)
    parts.append(sh)
    parts.append(boxes("Accents", [((x0, -0.0225, 0.046), (L - 0.03, 0.0012, 0.0025)), ((x0, -0.0225, -0.042), (L - 0.03, 0.0012, 0.0025)),
                                   ((x0 + 0.0015, -0.0225, 0.002), (0.004, 0.0012, 0.07))], accent, c))
    parts += [torus(f"Fan Ring {i}", (fx, -0.0222, fz), 0.0452, 0.0012, accent, c, axis="y", seg=72, rseg=8) for i, (fx, fz) in enumerate(fans)]
    rotors = []
    for i, (fx, fz) in enumerate(fans):
        b = blades(f"Fan {i}", 11, 0.017, 0.043, 0.02, 30, 0, blade_m, c, axis="y", sweep=28)
        b.location = (fx, -0.012, fz)
        rotors.append(pivot(f"Rotor {i}", [b, cyl(f"Hub {i}", (fx, -0.012, fz), 0.017, 0.012, blade_m, c, axis="y", seg=48),
                                           cyl(f"Hub Cap {i}", (fx, -0.0182, fz), 0.0135, 0.0004, accent, c, axis="y", seg=48)], (fx, -0.012, fz), c))
    parts.append(boxes("Fins", [((-0.098 + i * 0.0024, -0.0005, 0.002), (0.0005, 0.012, 0.086)) for i in range(int(round((L - 0.0086) / 0.0024)))], fin_m, c))
    parts.append(cyls("Heatpipes", [((x0, 0.0035, z), 0.003, L - 0.015, "x", 16) for z in (-0.02, 0.0, 0.02)], mat("Copper", (0.75,0.4,0.25), metal=1.0, rough=0.3), c))
    parts.append(box("PCB", (0.0, 0.0068, -0.003), (0.205, 0.0016, 0.1), pcb_m, c))
    fx = -0.0485    # fingers' shift from the first export, towards the bracket
    tab = box("Finger Tab", (0.05 + fx, 0.0068, -0.0575), (0.082, 0.0016, 0.011), pcb_m, c)
    cut(tab, boxes("cut", [((0.0295 + fx, 0.0068, -0.06), (0.002, 0.01, 0.012))], None, c))    # key notch
    parts.append(tab)
    fingers = []
    for i in range(62):
        x = 0.0095 + fx + i * 0.00132
        if abs(x - (0.0295 + fx)) < 0.0018: continue
        for y in (0.0059, 0.0077):
            fingers.append(((x, y, -0.0585), (0.0009, 0.0003, 0.0075)))
    parts.append(boxes("Fingers", fingers, gold, c))
    bp = box("Backplate", (x0 - 0.0025, 0.0094, -0.002), (L - 0.015, 0.0012, 0.094), back_m, c)
    cut(bp, boxes("cut", [((0.02 + i * 0.011, 0.0094, 0.03), (0.005, 0.01, 0.025)) for i in range(6)], None, c))
    parts.append(bp)
    parts.append(box("Power Socket", (0.085, 0.002, 0.052), (0.02, 0.009, 0.006), black, c))
    parts.append(boxes("Power Pins", [((0.0785 + i * 0.0043, j * 0.004, 0.0552), (0.0025, 0.0025, 0.0004)) for i in range(4) for j in range(2)], mat("Pin Holes", (0.06,0.06,0.07), rough=0.9), c))
    br = box("Bracket", (-0.1065, 0.0, 0.005), (0.0012, 0.02, 0.12), silver, c)
    cut(br, boxes("cut", [((-0.1065, 0.0, -0.03 + i * 0.008), (0.01, 0.012, 0.004)) for i in range(4)], None, c))
    parts.append(br)
    parts.append(box("Bracket Tab", (-0.1015, 0.0, 0.0645), (0.011, 0.02, 0.0012), silver, c))
    parts.append(boxes("Ports", [((-0.1075, 0.0, 0.012 + i * 0.016), (0.003, 0.012, 0.011)) for i in range(3)] + [((-0.1075, 0.0, 0.058), (0.003, 0.014, 0.006))], black, c))
    gpu = join(f"{name} Mesh", parts, c); smooth(gpu)
    for r in rotors: smooth(r)
    parent_all(name, [gpu] + rotors, c)


def build_gpu_large():
    """The Leisure shelf's bigger card: 28.5 cm, three fans, a light shroud."""
    build_gpu("GPU Large", 0.285, ((-0.055, 0), (0.0375, 0), (0.13, 0)), (0.72,0.73,0.75), (0.1,0.1,0.11))


def build_ssd():
    """M.2 2280 NVMe SSD, 80 x 22 mm, gold fingers (M key) at -x, chips and label on top (+z)."""
    clear_coll("SSD"); c = coll("SSD")
    pcb_m = mat("SSD PCB", (0.01,0.012,0.02), rough=0.55)
    chip = mat("Chip", (0.02,0.02,0.022), rough=0.4)
    gold = mat("Gold", (0.8,0.58,0.18), metal=1.0, rough=0.3)
    sticker = mat("SSD Label", (0.05,0.05,0.06), metal=0.6, rough=0.4)
    ink = mat("Label Text", (0.85,0.85,0.82), rough=0.6)
    parts = []
    pcb = box("PCB", (0, 0, 0), (0.08, 0.022, 0.0008), pcb_m, c)
    cut(pcb, cyls("cut", [((0.04, 0, 0), 0.00175, 0.01, "z", 24)], None, c))
    cut(pcb, boxes("cut", [((-0.04, 0.0055, 0), (0.008, 0.0012, 0.01))], None, c))
    parts.append(pcb)
    fingers = []
    for i in range(30):
        y = -0.01 + i * 0.0007 + 0.0002
        if abs(y - 0.0055) < 0.0009: continue
        for z in (0.00042, -0.00042):
            fingers.append(((-0.0365, y, z), (0.0035, 0.00035, 0.00005)))
    parts.append(boxes("Fingers", fingers, gold, c))
    parts.append(boxes("Chips", [((-0.022, 0, 0.0009), (0.012, 0.012, 0.001)), ((-0.004, 0, 0.0009), (0.009, 0.01, 0.0008)),
                                 ((0.013, 0, 0.0009), (0.014, 0.012, 0.0011)), ((0.03, 0, 0.0009), (0.014, 0.012, 0.0011))], chip, c))
    parts.append(box("Label", (0.004, 0, 0.0016), (0.062, 0.02, 0.0002), sticker, c))
    parts.append(text("Label Text", "NVMe  1TB", (0.004, 0.003, 0.0018), (0, 0, 0), 0.004, ink, c))
    parts.append(text("Label Sub", "PCIe 3.0 x4  M.2 2280", (0.004, -0.004, 0.0018), (0, 0, 0), 0.0022, ink, c))
    ssd = join("SSD Mesh", parts, c); smooth(ssd)
    parent_all("SSD", [ssd], c)


def build_phone():
    """Smartphone, 78 x 165 x 8.5 mm, lying screen up: bottom at z 0, glass screen on +z, top of the
    screen towards +y, camera bump on the back."""
    clear_coll("Phone"); c = coll("Phone")
    body_m = mat("Phone Body", (0.06,0.065,0.075), metal=0.6, rough=0.4)
    glass = mat("Phone Glass", (0.004,0.004,0.005), rough=0.08)
    lens = mat("Lens", (0.002,0.002,0.003), rough=0.05)
    silver = mat("Silver", (0.6,0.62,0.65), metal=1.0, rough=0.35)

    def rounded(name, loc, w, h, t, r, m):
        x, y, z = loc
        return [boxes(name, [((x, y, z), (w - 2 * r, h, t)), ((x, y, z), (w, h - 2 * r, t))], m, c),
                cyls(name + " Corners", [((x + sx * (w / 2 - r), y + sy * (h / 2 - r), z), r, t, "z", 24)
                                         for sx in (-1, 1) for sy in (-1, 1)], m, c)]

    parts = rounded("Body", (0, 0, 0.00425), 0.078, 0.165, 0.0085, 0.009, body_m)
    parts += rounded("Screen", (0, 0, 0.0086), 0.0735, 0.1605, 0.0004, 0.0075, glass)
    parts += rounded("Camera Bump", (-0.022, 0.06, -0.0005), 0.024, 0.034, 0.001, 0.005, body_m)
    parts.append(cyls("Lenses", [((-0.022, 0.069, -0.0011), 0.0055, 0.0004, "z", 32), ((-0.022, 0.054, -0.0011), 0.0055, 0.0004, "z", 32)], lens, c))
    parts.append(cyls("Lens Rings", [((-0.022, 0.069, -0.001), 0.0063, 0.0003, "z", 32), ((-0.022, 0.054, -0.001), 0.0063, 0.0003, "z", 32)], silver, c))
    parts.append(boxes("Buttons", [((0.0392, 0.03, 0.00425), (0.0012, 0.016, 0.0028)),
                                   ((-0.0392, 0.038, 0.00425), (0.0012, 0.012, 0.0028)),
                                   ((-0.0392, 0.022, 0.00425), (0.0012, 0.012, 0.0028))], body_m, c))
    phone = join("Phone Mesh", parts, c); smooth(phone, 40)
    parent_all("Phone", [phone], c)


def build_monitor():
    """24-inch monitor, 540 x 320 mm panel on a stand: base bottom at z 0, screen facing -y.
    Ports face the back (+y) low on the rear housing: power at x -0.09, HDMI at x 0.05, DisplayPort at x 0.085,
    their openings at y 0.038, z 0.17. PCMonitorStage.cs uses the HDMI numbers."""
    clear_coll("Monitor"); c = coll("Monitor")
    shell = mat("Monitor Shell", (0.025,0.026,0.03), metal=0.2, rough=0.5)
    stand_m = mat("Monitor Stand", (0.12,0.125,0.135), metal=0.7, rough=0.35)
    screen = mat("Monitor Screen", (0.004,0.004,0.006), rough=0.08)
    black = mat("Black", (0.005,0.005,0.005), rough=0.8)
    ink = mat("Label Text", (0.85,0.85,0.82), rough=0.6)
    parts = []
    W, H, T, bottom = 0.54, 0.32, 0.022, 0.1
    zc = bottom + H / 2
    panel = box("Panel", (0, 0, zc), (W, T, H), shell, c); bevel(panel, 0.004, seg=3); parts.append(panel)
    parts.append(box("Screen", (0, -T / 2 - 0.0003, zc + 0.006), (W - 0.014, 0.0008, H - 0.026), screen, c))
    housing = box("Rear Housing", (0, T / 2 + 0.0125, zc - 0.01), (0.34, 0.025, 0.2), shell, c); bevel(housing, 0.006, seg=3); parts.append(housing)
    parts.append(box("Neck", (0, 0.05, 0.135), (0.05, 0.022, 0.25), stand_m, c))
    parts.append(box("Neck Plate", (0, 0.039, 0.24), (0.09, 0.006, 0.09), stand_m, c))
    base = box("Base", (0, 0.03, 0.006), (0.24, 0.18, 0.012), stand_m, c); bevel(base, 0.005, seg=3); parts.append(base)
    # Ports in the rear housing, openings facing +y.
    yb = T / 2 + 0.025
    parts.append(box("HDMI Port", (0.05, yb, 0.17), (0.0155, 0.004, 0.006), black, c))
    parts.append(box("DP Port", (0.085, yb, 0.17), (0.017, 0.004, 0.0065), black, c))
    parts.append(box("Power Port", (-0.09, yb, 0.17), (0.026, 0.004, 0.018), black, c))
    for name, x in (("HDMI", 0.05), ("DP", 0.085), ("AC", -0.09)):
        parts.append(text(f"Label {name}", name, (x, yb + 0.0003, 0.155), (90, 0, 180), 0.006, ink, c))
    parts.append(cyl("Power Light", (0.24, -T / 2 - 0.0002, bottom + 0.006), 0.0015, 0.0006, mat("Standby LED", (1.0,0.55,0.1), emit=3.0), c, axis="y", seg=16))
    mon = join("Monitor Mesh", parts, c); smooth(mon, 40)
    parent_all("Monitor", [mon], c)


def build_hdmi_plug():
    """HDMI cable plug: metal tip at -y (tip front at y -0.028), housing to y 0.02, strain relief to y 0.035."""
    clear_coll("HDMI Plug"); c = coll("HDMI Plug")
    housing_m = mat("Plug Housing", (0.02,0.02,0.022), rough=0.6)
    silver = mat("Silver", (0.6,0.62,0.65), metal=1.0, rough=0.35)
    black = mat("Black", (0.005,0.005,0.005), rough=0.8)
    parts = []
    h = box("Housing", (0, 0.002, 0), (0.021, 0.036, 0.011), housing_m, c); bevel(h, 0.002, seg=2); parts.append(h)
    parts.append(box("Tip", (0, -0.022, 0), (0.014, 0.012, 0.0045), silver, c))
    parts.append(box("Tip Inside", (0, -0.0281, 0), (0.011, 0.0004, 0.0025), black, c))
    parts.append(cyl("Strain Relief", (0, 0.0275, 0), 0.0038, 0.015, housing_m, c, axis="y", seg=16, r2=0.0028))
    plug = join("HDMI Plug Mesh", parts, c); smooth(plug, 40)
    parent_all("HDMI Plug", [plug], c)


def _wires(name, xs, zs, y0, y1, colours, c, r=0.0011):
    """Single wires leaving the back (+y) of a power plug, one per pin, coloured in turn."""
    out = []
    for k, m in enumerate(colours):
        items = [((x, (y0 + y1) / 2, z), r, y1 - y0, "y", 8) for i, x in enumerate(xs) for j, z in enumerate(zs) if (i + j * len(xs)) % len(colours) == k]
        if items: out.append(cyls(f"{name} {k}", items, m, c))
    return out


def _power_plug(name, cols, pitch, width, depth, length, colours, c):
    """Molex Mini-Fit plug (24-pin ATX, 8-pin CPU or PCIe): pins in 2 rows facing -y, latch on +z,
    wires out of the back. Tip front at y -length/2, wires end at y length/2 + 0.019."""
    housing_m = mat("Plug Housing", (0.02,0.02,0.022), rough=0.6)
    holes_m = mat("Pin Holes", (0.06,0.06,0.07), rough=0.9)
    parts = []
    h = box("Housing", (0, 0, 0), (width, length, depth), housing_m, c); bevel(h, 0.0006); parts.append(h)
    xs = [-pitch * (cols - 1) / 2 + i * pitch for i in range(cols)]
    zs = (-depth / 4, depth / 4)
    parts.append(boxes("Holes", [((x, -length / 2 - 0.0002, z), (pitch * 0.75, 0.0006, depth * 0.36)) for x in xs for z in zs], holes_m, c))
    parts.append(box("Latch", (0, 0.002, depth / 2 + 0.0012), (0.006, 0.013, 0.0016), housing_m, c))
    parts.append(box("Latch Hook", (0, -length / 2 + 0.003, depth / 2 + 0.0022), (0.006, 0.003, 0.0016), housing_m, c))
    parts += _wires("Wires", xs, zs, length / 2, length / 2 + 0.019, colours, c)
    plug = join(f"{name} Mesh", parts, c); smooth(plug, 40)
    parent_all(name, [plug], c)


def build_atx_plug():
    """24-pin ATX power plug, 52 x 15 mm: pins face -y (tip front at y -0.011), wires out of +y to y 0.03."""
    clear_coll("ATX Plug"); c = coll("ATX Plug")
    black = mat("Wire Black", (0.01,0.01,0.012), rough=0.5)
    yellow = mat("Wire Yellow", (0.85,0.65,0.05), rough=0.5)
    red = mat("Wire Red", (0.7,0.05,0.04), rough=0.5)
    orange = mat("Wire Orange", (0.85,0.35,0.05), rough=0.5)
    _power_plug("ATX Plug", 12, 0.0042, 0.0515, 0.0152, 0.022, [black, yellow, black, red, black, orange], c)


def build_eight_pin_plug():
    """8-pin (2 x 4) CPU or PCIe power plug, 18.5 x 9.5 mm: pins face -y (tip front at y -0.01),
    wires out of +y to y 0.029."""
    clear_coll("8-pin Plug"); c = coll("8-pin Plug")
    black = mat("Wire Black", (0.01,0.01,0.012), rough=0.5)
    yellow = mat("Wire Yellow", (0.85,0.65,0.05), rough=0.5)
    _power_plug("8-pin Plug", 4, 0.0042, 0.0185, 0.0095, 0.02, [yellow, black], c)


def build_power_plug():
    """IEC C13 mains plug (PC and monitor power cords): face with three holes at -y (tip front at
    y -0.015), strain relief out of +y to y 0.033."""
    clear_coll("Power Plug"); c = coll("Power Plug")
    body_m = mat("Plug Housing", (0.02,0.02,0.022), rough=0.6)
    holes_m = mat("Pin Holes", (0.06,0.06,0.07), rough=0.9)
    parts = []
    h = box("Housing", (0, -0.001, 0), (0.024, 0.028, 0.015), body_m, c); bevel(h, 0.002, seg=2); parts.append(h)
    parts.append(boxes("Holes", [((x, -0.0152, z), (0.0022, 0.0006, 0.0055)) for x, z in ((-0.0065, -0.002), (0.0065, -0.002))]
                       + [((0, -0.0152, 0.0035), (0.0055, 0.0006, 0.0022))], holes_m, c))
    parts.append(cyl("Strain Relief", (0, 0.023, 0), 0.0052, 0.02, body_m, c, axis="y", seg=16, r2=0.0035))
    plug = join("Power Plug Mesh", parts, c); smooth(plug, 40)
    parent_all("Power Plug", [plug], c)


def build_eps_header():
    """The board's 8-pin CPU power header, 19.5 x 9.8 mm, 11.5 mm tall: bottom at z 0, pin holes on top
    (+z), latch tab on +y."""
    clear_coll("EPS Header"); c = coll("EPS Header")
    body_m = mat("Header Plastic", (0.015,0.015,0.017), rough=0.6)
    holes_m = mat("Pin Holes", (0.06,0.06,0.07), rough=0.9)
    gold = mat("Gold", (0.8,0.58,0.18), metal=1.0, rough=0.3)
    parts = []
    b = box("Body", (0, 0, 0.00575), (0.0195, 0.0098, 0.0115), body_m, c); bevel(b, 0.0004); parts.append(b)
    xs = [-0.0063 + i * 0.0042 for i in range(4)]
    parts.append(boxes("Holes", [((x, y, 0.0116), (0.0032, 0.0032, 0.0004)) for x in xs for y in (-0.0021, 0.0021)], holes_m, c))
    parts.append(box("Tab", (0, 0.0055, 0.008), (0.006, 0.0014, 0.005), body_m, c))
    parts.append(boxes("Solder Pins", [((x, y, -0.0006), (0.0012, 0.0012, 0.0012)) for x in xs for y in (-0.0021, 0.0021)], gold, c))
    header = join("EPS Header Mesh", parts, c); smooth(header, 40)
    parent_all("EPS Header", [header], c)


def build_power_strip():
    """Five-outlet power strip, 300 x 55 x 38 mm: bottom at z 0, outlets on top, switch at -x, its own
    cord out of the -x end (end at x -0.17, z 0.012). Two wall plugs sit in the last outlets
    (x 0.06 and 0.11); their cords leave straight up from z 0.074."""
    clear_coll("Power Strip"); c = coll("Power Strip")
    body_m = mat("Strip Body", (0.82,0.82,0.8), rough=0.45)
    face_m = mat("Outlet Face", (0.7,0.7,0.68), rough=0.5)
    holes_m = mat("Pin Holes", (0.06,0.06,0.07), rough=0.9)
    plug_m = mat("Plug Housing", (0.02,0.02,0.022), rough=0.6)
    red = mat("Switch Red", (0.8,0.08,0.05), rough=0.35, emit=1.5)
    parts = []
    body = box("Body", (0, 0, 0.019), (0.30, 0.055, 0.038), body_m, c); bevel(body, 0.006, seg=3); parts.append(body)
    outlets = [-0.09 + i * 0.05 for i in range(5)]
    parts.append(cyls("Outlet Faces", [((x, 0, 0.0385), 0.018, 0.002, "z", 40) for x in outlets], face_m, c))
    parts.append(boxes("Outlet Slots", [((x + dx, 0.002, 0.0396), (0.0018, 0.008, 0.0004)) for x in outlets for dx in (-0.0063, 0.0063)], holes_m, c))
    parts.append(cyls("Outlet Ground", [((x, -0.009, 0.0396), 0.0024, 0.0004, "z", 16) for x in outlets], holes_m, c))
    sw = box("Switch", (-0.13, 0, 0.04), (0.022, 0.03, 0.006), red, c); bevel(sw, 0.002); parts.append(sw)
    parts.append(cyl("Cord", (-0.16, 0, 0.012), 0.004, 0.02, plug_m, c, axis="x", seg=16))
    for x in outlets[3:]:
        p = box("Wall Plug", (x, 0, 0.051), (0.034, 0.022, 0.026), plug_m, c); bevel(p, 0.003, seg=2); parts.append(p)
        parts.append(cyl("Wall Plug Relief", (x, 0, 0.069), 0.0055, 0.01, plug_m, c, seg=16, r2=0.004))
    strip = join("Power Strip Mesh", parts, c); smooth(strip, 40)
    parent_all("Power Strip", [strip], c)


def build_usb_stick():
    """USB-A installer stick, 18 x 46 x 8 mm: metal connector at -y (tip front at y -0.012, 12 x 4.5 mm,
    wide side along x), body from y 0 to y 0.034, key ring hole at the back. Label on +z."""
    clear_coll("USB Stick"); c = coll("USB Stick")
    body_m = mat("USB Body", (0.04,0.32,0.36), rough=0.45)
    grip_m = mat("Plug Housing", (0.02,0.02,0.022), rough=0.6)
    silver = mat("Silver", (0.6,0.62,0.65), metal=1.0, rough=0.35)
    black = mat("Black", (0.005,0.005,0.005), rough=0.8)
    white = mat("Label Text", (0.85,0.85,0.82), rough=0.6)
    parts = []
    b = box("Body", (0, 0.017, 0), (0.018, 0.034, 0.008), body_m, c); bevel(b, 0.002, seg=3)
    cut(b, cyl("Ring Hole Cut", (0, 0.03, 0), 0.0022, 0.02, None, c, seg=20))
    parts.append(b)
    parts.append(box("Grip", (0, 0.0015, 0), (0.0184, 0.003, 0.0084), grip_m, c))
    shell = box("Connector", (0, -0.006, 0), (0.012, 0.012, 0.0045), silver, c)
    cut(shell, box("Connector Cut", (0, -0.008, 0), (0.0108, 0.012, 0.0035), None, c))
    parts.append(shell)
    parts.append(box("Tongue", (0, -0.007, -0.0008), (0.0105, 0.01, 0.0015), black, c))
    parts.append(boxes("Contacts", [((-0.0036 + i * 0.0024, -0.009, 0.0000), (0.0012, 0.005, 0.0002)) for i in range(4)],
                       mat("Gold", (0.8,0.58,0.18), metal=1.0, rough=0.3), c))
    parts.append(text("Label", "OS SETUP", (0, 0.016, 0.0041), (0, 0, -90), 0.0032, white, c))
    stick = join("USB Stick Mesh", parts, c); smooth(stick, 40)
    parent_all("USB Stick", [stick], c)


# ---------- room ----------

def build_office_chair():
    """Office chair: five-star base 0.64 m across on casters, gas lift, seat top at 0.53 m, backrest to
    about 1.04 m, armrests. Bottom at z 0, seat front towards -y."""
    clear_coll("Office Chair"); c = coll("Office Chair")
    fabric = mat("Chair Fabric", (0.035,0.05,0.075), rough=0.95)
    plastic = mat("Chair Plastic", (0.02,0.02,0.022), rough=0.6)
    metal = mat("Chair Metal", (0.45,0.46,0.48), metal=1.0, rough=0.35)
    parts = []
    # Base: five legs sloping down from the hub, a caster under each tip.
    parts.append(cyl("Hub", (0, 0, 0.085), 0.045, 0.05, plastic, c, seg=24))
    for i in range(5):
        a = -90 + 72 * i
        ca, sa = math.cos(math.radians(a)), math.sin(math.radians(a))
        leg = box(f"Leg {i}", (0.17 * ca, 0.17 * sa, 0.072), (0.29, 0.045, 0.03), plastic, c, rot=(0, 5, a))
        bevel(leg, 0.008, seg=2); parts.append(leg)
        parts.append(box(f"Caster Fork {i}", (0.31 * ca, 0.31 * sa, 0.052), (0.03, 0.035, 0.03), plastic, c, rot=(0, 0, a)))
        parts.append(cyls(f"Caster {i}", [((0.31 * ca, 0.31 * sa, 0.026), 0.026, 0.024, "x", 20, None, (0, 0, a + 90))], plastic, c))
    # Gas lift: a plastic cover over the lower tube, the chrome piston above it.
    parts.append(cyl("Lift Cover", (0, 0, 0.2), 0.03, 0.18, plastic, c, seg=24))
    parts.append(cyl("Piston", (0, 0, 0.35), 0.014, 0.12, metal, c, seg=20))
    parts.append(box("Mechanism", (0, 0.01, 0.425), (0.2, 0.22, 0.04), plastic, c))
    parts.append(box("Lever", (0.15, -0.02, 0.418), (0.1, 0.014, 0.01), plastic, c))
    # Seat: a plastic shell under a padded cushion.
    parts.append(box("Seat Shell", (0, 0, 0.455), (0.5, 0.48, 0.022), plastic, c))
    cushion = box("Seat Cushion", (0, 0, 0.495), (0.49, 0.47, 0.07), fabric, c); bevel(cushion, 0.025, seg=4); parts.append(cushion)
    # Backrest on a spine from the back of the seat, leaning back a little.
    parts.append(box("Back Bracket", (0, 0.23, 0.44), (0.06, 0.12, 0.02), plastic, c))
    parts.append(box("Spine", (0, 0.29, 0.6), (0.06, 0.025, 0.32), plastic, c, rot=(-8, 0, 0)))
    back = box("Back Cushion", (0, 0.315, 0.78), (0.46, 0.07, 0.52), fabric, c, rot=(-10, 0, 0)); bevel(back, 0.03, seg=4); parts.append(back)
    shell = box("Back Shell", (0, 0.355, 0.78), (0.44, 0.02, 0.49), plastic, c, rot=(-10, 0, 0)); bevel(shell, 0.008, seg=2); parts.append(shell)
    # Armrests.
    for sx in (-1, 1):
        parts.append(box(f"Arm Mount {sx}", (sx * 0.22, 0.02, 0.44), (0.07, 0.05, 0.02), plastic, c))
        parts.append(box(f"Arm Post {sx}", (sx * 0.255, 0.02, 0.57), (0.03, 0.05, 0.24), plastic, c))
        pad = box(f"Arm Pad {sx}", (sx * 0.255, 0.0, 0.69), (0.07, 0.26, 0.035), plastic, c); bevel(pad, 0.012, seg=3); parts.append(pad)
    chair = join("Office Chair Mesh", parts, c); smooth(chair, 40)
    parent_all("Office Chair", [chair], c)


def build_door():
    """Office door, 0.9 x 2.1 m leaf in a frame 1.04 x 2.17 m: bottom at z 0, centred on x, the frame
    0.07 m deep around y 0. Room side towards -y, lever handles on both faces at +x, hinges at -x."""
    clear_coll("Door"); c = coll("Door")
    wood = mat("Door Wood", (0.42,0.27,0.16), rough=0.6)
    panel_m = mat("Door Panel", (0.34,0.21,0.12), rough=0.65)
    frame_m = mat("Door Frame", (0.82,0.82,0.8), rough=0.5)
    metal = mat("Door Metal", (0.62,0.63,0.65), metal=1.0, rough=0.3)
    parts = []
    parts.append(box("Leaf", (0, 0, 1.0525), (0.894, 0.04, 2.095), wood, c))
    for sy in (-1, 1):
        y = sy * 0.0215
        parts.append(boxes(f"Panels {sy}", [((0, y, 1.5), (0.62, 0.004, 0.86)), ((0, y, 0.56), (0.62, 0.004, 0.72))], panel_m, c))
        parts.append(cyls(f"Rose {sy}", [((0.36, sy * 0.025, 1.0), 0.028, 0.01, "y", 24)], metal, c))
        parts.append(cyls(f"Neck {sy}", [((0.36, sy * 0.036, 1.0), 0.009, 0.022, "y", 16)], metal, c))
        lever = box(f"Lever {sy}", (0.305, sy * 0.047, 1.0), (0.13, 0.018, 0.018), metal, c); bevel(lever, 0.005, seg=2); parts.append(lever)
    parts.append(box("Kick Plate", (0, -0.0212, 0.12), (0.8, 0.002, 0.2), metal, c))
    parts.append(boxes("Hinges", [((-0.448, 0, z), (0.012, 0.03, 0.1)) for z in (0.25, 1.05, 1.85)], metal, c))
    frame = boxes("Frame", [((-0.485, 0, 1.085), (0.07, 0.07, 2.17)), ((0.485, 0, 1.085), (0.07, 0.07, 2.17)),
                            ((0, 0, 2.135), (1.04, 0.07, 0.07))], frame_m, c)
    parts.append(frame)
    door = join("Door Mesh", parts, c); smooth(door, 40)
    parent_all("Door", [door], c)


def build_window():
    """Window for a 1.2 x 1.2 m opening: frame with a middle mullion, trim and a sill on the room side.
    Origin at the centre of the opening, room side towards -y. No glass (Unity adds a see-through pane)."""
    clear_coll("Window"); c = coll("Window")
    frame_m = mat("Window Frame", (0.86,0.87,0.87), rough=0.4)
    sill_m = mat("Window Sill", (0.78,0.78,0.76), rough=0.45)
    W, H, p, d = 1.2, 1.2, 0.06, 0.08
    parts = []
    frame = boxes("Frame", [((0, 0, H / 2 - p / 2), (W, d, p)), ((0, 0, -H / 2 + p / 2), (W, d, p)),
                            ((-W / 2 + p / 2, 0, 0), (p, d, H - 2 * p)), ((W / 2 - p / 2, 0, 0), (p, d, H - 2 * p)),
                            ((0, 0, 0), (0.04, 0.06, H - 2 * p))], frame_m, c)
    parts.append(frame)
    parts.append(boxes("Trim", [((0, -0.045, H / 2 + 0.025), (W + 0.1, 0.01, 0.05)),
                                ((-W / 2 - 0.025, -0.045, 0), (0.05, 0.01, H)), ((W / 2 + 0.025, -0.045, 0), (0.05, 0.01, H))], frame_m, c))
    sill = box("Sill", (0, -0.08, -H / 2 - 0.015), (W + 0.1, 0.16, 0.03), sill_m, c); bevel(sill, 0.008, seg=2); parts.append(sill)
    window = join("Window Mesh", parts, c); smooth(window, 40)
    parent_all("Window", [window], c)


def build_parts_rack():
    """Leisure's parts rack: steel posts (front 1.02 m, back 1.1 m) with slots, levelling feet, three
    wooden boards (tops at 0.09, 0.70 and 1.00 m), rails under each, X straps on the sides and a back
    rail. 0.64 x 0.30 m, origin on the floor at the centre, front towards -y."""
    clear_coll("Parts Rack"); c = coll("Parts Rack")
    steel = mat("Rack Steel", (0.12,0.13,0.14), metal=0.7, rough=0.4)
    wood = mat("Rack Wood", (0.55,0.42,0.3), rough=0.6)
    rubber = mat("Rack Foot", (0.02,0.02,0.02), rough=0.9)
    W, D, t, foot = 0.64, 0.30, 0.03, 0.012
    tops = (0.09, 0.70, 1.00)
    corners = [(sx * (W/2 - t/2), sy * (D/2 - t/2)) for sy in (-1, 1) for sx in (-1, 1)]
    parts = []
    posts = boxes("Posts", [((x, y, foot + (h - foot) / 2), (t, t, h - foot))
                            for (x, y), h in zip(corners, (1.02, 1.02, 1.10, 1.10))], steel, c)
    # A column of slots down the outer side of each post.
    cut(posts, boxes("cut", [((sx * (W/2 - 0.001), y, z), (0.006, 0.012, 0.004))
                             for sx in (-1, 1) for y in (-(D/2 - t/2), D/2 - t/2) for z in [0.15 + i * 0.03 for i in range(28)]], None, c))
    bevel(posts, 0.002)
    parts.append(posts)
    parts.append(cyls("Feet", [((x, y, foot / 2), 0.013, foot, "z", 20) for x, y in corners], rubber, c))
    for i, top in enumerate(tops):
        board = box(f"Board {i}", (0, 0, top - 0.01), (W, D, 0.02), wood, c)
        cut(board, boxes("cut", [((x, y, top - 0.01), (t + 0.002, t + 0.002, 0.04)) for x, y in corners], None, c))
        bevel(board, 0.002)
        parts.append(board)
        z = top - 0.026
        parts.append(boxes(f"Rails {i}", [((0, sy * (D/2 - 0.008), z), (W - 2 * t, 0.012, 0.012)) for sy in (-1, 1)]
                                        + [((sx * (W/2 - t - 0.006), 0, z), (0.012, D - 2 * t, 0.012)) for sx in (-1, 1)], steel, c))
    parts.append(box("Back Rail", (0, D/2 - t/2, 1.06), (W - 2 * t, 0.015, 0.03), steel, c))
    span_y, span_z = D - 2 * t, tops[1] - 0.04 - (tops[0] + 0.01)
    length, angle = math.hypot(span_y, span_z), math.degrees(math.atan2(span_z, span_y))
    mid = (tops[0] + 0.01 + tops[1] - 0.04) / 2
    parts.append(boxes("Straps", [((sx * (W/2 - t/2), 0, mid), (0.003, length, 0.012), (a, 0, 0)) for sx in (-1, 1) for a in (angle, -angle)], steel, c))
    rack = join("Parts Rack Mesh", parts, c); smooth(rack, 40)
    parent_all("Parts Rack", [rack], c)


def build_ram_spreader(name, plate_rgb, toothed):
    """Heat spreader for the team's DDR stick, in the stick's own space (Unity x up = Blender x, Unity
    y = Blender z, Unity z = Blender y): two plates over the chip area, clear of the gold contacts
    (x < -0.01), joined by a top spine; toothed or flat on top; a dark label plate on the chip side."""
    clear_coll(name); c = coll(name)
    plate_m = mat(f"{name} Plate", plate_rgb, metal=0.75, rough=0.35)
    trim = mat("Spreader Trim", (0.03,0.03,0.035), metal=0.4, rough=0.5)
    L, x0, x1 = 0.097, -0.009, 0.0245
    parts = []
    for side, (z0, z1) in (("Front", (0.0058, 0.0072)), ("Back", (-0.0058, -0.0044))):
        plate = box(f"Plate {side}", ((x0 + x1) / 2, 0, (z0 + z1) / 2), (x1 - x0, L, z1 - z0), plate_m, c)
        zf = z1 if z1 > 0 else z0
        # Shallow grooves across the face.
        cut(plate, boxes("cut", [((x0 + 0.006 + i * 0.0045, 0, zf), (0.0012, L - 0.012, 0.0008)) for i in range(6)], None, c))
        bevel(plate, 0.0004, seg=1)
        parts.append(plate)
    top_h = 0.0045 if toothed else 0.003
    spine = box("Spine", (0.0225 + top_h / 2, 0, 0.0007), (top_h, L, 0.013), plate_m, c)
    if toothed:
        cut(spine, boxes("cut", [((0.0225 + top_h, -L / 2 + 0.008 + i * 0.0116, 0.0007), (0.005, 0.0055, 0.02)) for i in range(8)], None, c))
    bevel(spine, 0.0004, seg=1)
    parts.append(spine)
    parts.append(box("Label", (0.006, 0, 0.0074), (0.008, 0.045, 0.0004), trim, c))
    if not toothed:
        parts.append(box("Top Line", (0.0225 + top_h + 0.0002, 0, 0.0007), (0.0004, L - 0.01, 0.004), trim, c))
    spreader = join(f"{name} Mesh", parts, c); smooth(spreader, 40)
    parent_all(name, [spreader], c)


def build_cleaning_cloth():
    """Folded microfibre cleaning cloth, 90 x 70 x 9 mm, lying flat (bottom at z 0): two soft layers,
    the top one a little smaller with a rolled fold along -x, a darker stitched hem and a small label tag."""
    clear_coll("Cleaning Cloth"); c = coll("Cleaning Cloth")
    cloth_m = mat("Cloth", (0.08,0.42,0.62), rough=0.95)
    hem_m = mat("Cloth Hem", (0.03,0.2,0.32), rough=0.9)
    tag_m = mat("Cloth Tag", (0.88,0.88,0.84), rough=0.7)
    parts = []
    low = box("Layer Low", (0, 0, 0.002), (0.09, 0.07, 0.004), cloth_m, c); bevel(low, 0.0018, seg=3); parts.append(low)
    high = box("Layer High", (0.002, -0.001, 0.0062), (0.086, 0.067, 0.0042), cloth_m, c); bevel(high, 0.0018, seg=3); parts.append(high)
    parts.append(cyl("Fold", (-0.043, -0.001, 0.0042), 0.0042, 0.067, cloth_m, c, axis="y", seg=16))
    w, d, z = 0.08, 0.059, 0.0085
    parts.append(boxes("Hem", [((0.003, -d / 2, z), (w, 0.0012, 0.0003)), ((0.003, d / 2, z), (w, 0.0012, 0.0003)),
                               ((0.003 + w / 2, 0, z), (0.0012, d, 0.0003))], hem_m, c))
    parts.append(box("Tag", (0.036, 0.022, z + 0.0002), (0.012, 0.009, 0.0004), tag_m, c))
    cloth = join("Cleaning Cloth Mesh", parts, c); smooth(cloth, 45)
    parent_all("Cleaning Cloth", [cloth], c)


def build_ram_spreader_ddr4():
    build_ram_spreader("RAM Spreader DDR4", (0.6,0.08,0.08), True)


def build_ram_spreader_ddr5():
    build_ram_spreader("RAM Spreader DDR5", (0.82,0.83,0.85), False)


def build_motherboard_detail():
    """Mesh replacements for the team's existing anchors; normalized cubes/cylinders keep their bounds.
    Surface Components uses real metres, converted to the team's board units by the Unity builder.
    """
    import random
    clear_coll("Motherboard Detail"); c = coll("Motherboard Detail")
    pcb = mat("MB PCB", (0.08, 0.12, 0.1), rough=0.7)
    edge = mat("MB Edge", (0.12, 0.16, 0.11), rough=0.8)
    plastic = mat("MB Plastic", (0.035, 0.04, 0.045), rough=0.5)
    recess = mat("MB Recess", (0.008, 0.01, 0.012), rough=0.9)
    blue = mat("MB Blue", (0.08, 0.2, 0.3), rough=0.5)
    silver = mat("MB Silver", (0.62, 0.65, 0.66), metal=0.85, rough=0.3)
    gold = mat("MB Gold", (0.76, 0.58, 0.25), metal=0.8, rough=0.35)
    models = []

    def finish(name, pieces, cylinder=False):
        o = join(name, pieces, c)
        if name == "PCB":
            o.data.materials.append(edge)
            uv = o.data.uv_layers.new(name="UVMap")
            for face in o.data.polygons:
                face.material_index = 0 if abs(face.normal.z) > 0.9 else 1
                for loop in face.loop_indices:
                    v = o.data.vertices[o.data.loops[loop].vertex_index].co
                    uv.data[loop].uv = (v.x / 0.2 + 0.5, v.y / 0.3 + 0.5)
        lo = Vector([min(v.co[k] for v in o.data.vertices) for k in range(3)])
        hi = Vector([max(v.co[k] for v in o.data.vertices) for k in range(3)])
        for v in o.data.vertices:
            v.co = Vector([(v.co[k] - (lo[k]+hi[k])/2) / (hi[k]-lo[k]) for k in range(3)])
            if cylinder: v.co.z *= 2
        # Match direct Unity mesh use, compensating the FBX export's usual 180-degree turn.
        o.data.transform(Matrix.Rotation(math.pi, 4, "Z"))
        models.append(o)

    board = box("Board", (0, 0, 0), (0.2, 0.3, 0.015), pcb, c)
    bevel(board, 0.0006)
    finish("PCB", [board])

    socket = [box("Socket floor", (0, 0, -0.0035), (0.037, 0.045, 0.00425), recess, c)]
    socket += [box("Socket rim", (x, 0, 0.001), (0.003, 0.045, 0.00925), plastic, c) for x in (-0.017, 0.017)]
    socket += [box("Socket rim", (0, y, 0.001), (0.031, 0.003, 0.00925), plastic, c) for y in (-0.021, 0.021)]
    socket += [box("Socket insert", (0,0,0.0005), (0.03,0.038,0.001),recess,c)]
    socket += [boxes("Socket contacts", [((x*0.002, y*0.002, 0.0012), (0.00055, 0.00055, 0.0003)) for x in range(-7, 8) for y in range(-8, 9)], gold, c)]
    finish("CPU Socket", socket)
    bracket = box("Bracket", (0,0,0), (0.05,0.015,0.0085), plastic, c); bevel(bracket, 0.0006)
    finish("CPU Bracket", [bracket] + [cyl("Mount screw", (x,0,0.004), 0.0022, 0.0005, silver, c, seg=16) for x in (-0.019,0.019)])
    fins = [box("Plate", (0,0,-0.0033), (0.015,0.085,0.0019), silver,c)]
    fins += [box("VRM fin", (-0.0063+i*0.0021,0,0.0008), (0.0013,0.083,0.0069), silver,c) for i in range(7)]
    finish("VRM Heatsink", fins)

    def slot(name, width, length, long_x=False):
        pieces = [box("Slot floor", (0,0,-0.0033), (width,length,0.0019), plastic,c)]
        pieces += [box("Slot wall", (x,0,0.001), (width*0.17,length,0.0065), plastic,c) for x in (-width*0.415,width*0.415)]
        pieces += [box("Latch", (0,y,0), (width,length*0.035,0.0085),blue,c) for y in (-length*0.4825,length*0.4825)]
        pieces += [box("Contacts", (x,0,0.0022), (0.0003,length*0.9,0.0012), gold,c) for x in (-width*0.30,width*0.30)]
        pieces += [box("Key", (0,length*0.14,0), (width*0.6,0.001,0.006), plastic,c)]
        if long_x:
            for o in pieces:
                o.location = Matrix.Rotation(math.pi/2, 3, "Z") @ o.location
                o.rotation_euler.z = math.pi/2
        finish(name, pieces)
    slot("DIMM Slot",0.0115,0.115)
    slot("PCIe Slot",0.015,0.115,True)

    def header(name, width, length, rows):
        pieces = [box("Header floor", (0,0,-0.005), (width,length,0.0025),plastic,c)]
        pieces += [box("Header wall", (x,0,0), (0.001,length,0.0125),plastic,c) for x in (-(width-0.001)/2,(width-0.001)/2)]
        pieces += [box("Header divider", (0,-length/2+i*length/rows,0), (width,0.0007,0.0125),plastic,c) for i in range(rows+1)]
        pieces += [box("Header spine", (0,0,0), (0.0007,length,0.0125),plastic,c)]
        pieces += [boxes("Pin contacts", [((x,-length/2+(i+0.5)*length/rows,-0.002), (0.0007,0.0009,0.001)) for x in (-width/4,width/4) for i in range(rows)],gold,c)]
        finish(name,pieces)
    header("ATX Header",0.015,0.05,12)
    header("Small Header",0.0085,0.015,5)
    sata = box("SATA",(0,0,0),(0.0085,0.015,0.0125),plastic,c)
    cut(sata,box("SATA cut",(0,-0.0065,0),(0.006,0.005,0.007),None,c)); bevel(sata,0.0003)
    finish("SATA Header",[sata,box("SATA tongue",(0,-0.005,-0.001),(0.004,0.0005,0.0012),gold,c)])

    for name, length, count in (("Rear USB",0.082,4),("Rear Network",0.1,5)):
        shell = box("I/O shield",(0,0,0),(0.035,length,0.0185),silver,c)
        ys = [(i-(count-1)/2)*0.017 for i in range(count)]
        cut(shell,boxes("Port openings", [((-0.017,y,0),(0.006,0.012,0.008)) for y in ys],None,c))
        bevel(shell,0.00035)
        ports = [shell]
        for y in ys:
            ports += [box("Dark port",(-0.015,y,0),(0.001,0.012,0.008),recess,c),box("USB tongue",(-0.017,y,-0.001),(0.0005,0.009,0.0015),blue,c)]
        finish(name,ports)
    fins = [box("Chipset base",(0,0,-0.002),(0.045,0.045,0.0025),plastic,c)]
    fins += [box("Chipset fin",(-0.02+i*0.005,0,0.001),(0.002,0.043,0.0045),silver,c) for i in range(9)]
    finish("Chipset Heatsink",fins)
    finish("Battery Holder",[cyl("Battery cradle",(0,0,0),0.01425,0.017,plastic,c,seg=40),torus("Retainer",(0,0,0.008),0.013,0.0012,silver,c,seg=40,rseg=6)],True)
    finish("Battery Cell",[cyl("Coin cell",(0,0,0),0.0125,0.01,silver,c,seg=48),text("Cell label","CR2032\n  +",(0,0,0.0051),(0,0,0),0.003,plastic,c,extrude=0)],True)

    # Small discrete components occupy clear areas, outside all existing sockets and mounts.
    blocked = [(-0.085,0.0845,0.035,0.082),(-0.085,-0.015,0.035,0.1),
               (0.006,0.0825,0.047,0.079),(-0.0315,0.08,0.023,0.095),
               (0.058,0.0855,0.031,0.125),(0.089,0.0745,0.021,0.055),
               (0.089,0.0275,0.015,0.02),(0.089,0.0067,0.015,0.02),
               (0.089,-0.102,0.021,0.064),(0.0015,-0.0325,0.125,0.021),
               (0,-0.105,0.0985,0.021),(-0.0125,-0.0801,0.06,0.021),
               (0.045,-0.0696,0.055,0.055),(0.0015,-0.1313,0.125,0.021),
               (-0.0315,0,0.037,0.037),(0.02,0.01,0.095,0.036),(-0.052,0.139,0.03,0.025)]
    rng = random.Random(41)
    small, placed = [], []
    for i in range(450):
        x,y = rng.uniform(-0.09,0.09),rng.uniform(-0.135,0.135)
        if any(abs(x-a)<w/2+0.003 and abs(y-b)<d/2+0.003 for a,b,w,d in blocked): continue
        if any(abs(x-a)<0.007 and abs(y-b)<0.004 for a,b in placed): continue
        placed.append((x,y))
        chip = box("SMD resistor",(x,y,0.0082),(0.0035,0.0018,0.0014),plastic,c)
        small += [chip,boxes("Solder ends", [((x+dx,y,0.0082),(0.0007,0.0019,0.0014)) for dx in (-0.0015,0.0015)],silver,c)]
        if len(small)>=90: break
    for x,y in ((-0.057,0.045),(-0.057,0.061),(-0.057,0.077),(-0.057,0.093),(-0.057,0.109),(-0.077,-0.09),(-0.077,-0.111)):
        small += [cyl("Capacitor",(x,y,0.0105),0.0027,0.006,plastic,c,seg=16),cyl("Cap top",(x,y,0.0135),0.0026,0.0003,silver,c,seg=16)]
    for x in (-0.088,0.088):
        for y in (-0.138,0.138):small.append(torus("Mount pad",(x,y,0.00765),0.0025,0.0003,gold,c,seg=24,rseg=6))
    components = join("Surface Components",small,c)
    components.data.transform(Matrix.Rotation(math.pi,4,"Z"))
    parent_all("Motherboard Detail",models+[components],c)


if __name__ == "__main__":
    for build in (build_case, build_psu, build_case_fan, build_thermal_paste, build_screwdriver, build_screw, build_cpu_cooler, build_gpu, build_gpu_large, build_ssd, build_phone, build_monitor, build_hdmi_plug,
                  build_atx_plug, build_eight_pin_plug, build_power_plug, build_eps_header, build_power_strip, build_usb_stick,
                  build_office_chair, build_door, build_window, build_parts_rack, build_ram_spreader_ddr4, build_ram_spreader_ddr5, build_cleaning_cloth):
        build()
