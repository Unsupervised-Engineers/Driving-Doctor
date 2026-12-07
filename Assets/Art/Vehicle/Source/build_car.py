"""Driving Doctor - procedural old station-wagon (body + full interior) for Unity.
Run headless:  blender -b --factory-startup --python build_car.py -- <out_dir> [preview]
All coordinates below are authored in UNITY car-local space (x right, y up, z forward, origin on the ground
under the car centre, driver on the LEFT at x=-0.38) and converted with V() to Blender (x, z, y).
Exports <out_dir>/Car.fbx with objects: Body, Glass, HeadLens_L/R, TailLens_L/R, Wheel (front-right), SteeringWheel,
plus empties M_Origin/M_Right/M_Up/M_Front that the Unity setup uses to fix axes/handedness."""
import bpy, bmesh, math, sys, os
from mathutils import Vector, Matrix

argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
OUT = argv[0] if argv else os.path.dirname(os.path.abspath(__file__))
PREVIEW = len(argv) > 1 and argv[1] == "preview"

bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene


def V(x, y, z):
    return Vector((x, z, y))


def UV3(v):  # unity tuple -> blender vector
    return Vector((v[0], v[2], v[1]))


# ------------------------------------------------------------------ materials (names == Unity material names)
MAT_COLORS = {
    "Paint": (0.18, 0.02, 0.025), "Chrome": (0.8, 0.8, 0.82), "Rubber": (0.02, 0.02, 0.02),
    "BlackTrim": (0.03, 0.03, 0.03), "WheelWell": (0.01, 0.01, 0.01), "Reflector": (0.7, 0.7, 0.7),
    "Glass": (0.6, 0.7, 0.75), "HeadLens": (1, 0.95, 0.8), "TailLens": (0.6, 0.01, 0.01), "Amber": (0.9, 0.4, 0.02),
    "Dash": (0.025, 0.025, 0.027), "Leather": (0.12, 0.07, 0.04), "Fabric": (0.08, 0.06, 0.05), "Carpet": (0.03, 0.03, 0.03),
    "Headliner": (0.35, 0.32, 0.28), "DoorCard": (0.06, 0.045, 0.035), "Trim": (0.05, 0.05, 0.05),
    "Tire": (0.015, 0.015, 0.015), "Rim": (0.25, 0.25, 0.26), "Plate": (0.8, 0.78, 0.7), "Display": (0.1, 0.9, 0.6),
    "Interior": (0.06, 0.05, 0.04),
}
ML = list(MAT_COLORS.keys())


def mat(name):
    m = bpy.data.materials.get(name)
    if m is None:
        m = bpy.data.materials.new(name)
        m.use_nodes = True
        bsdf = next(n for n in m.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
        c = MAT_COLORS[name]
        bsdf.inputs["Base Color"].default_value = (c[0], c[1], c[2], 1)
        bsdf.inputs["Metallic"].default_value = 1.0 if name in ("Chrome", "Rim", "Reflector") else 0.0
        bsdf.inputs["Roughness"].default_value = 0.15 if name in ("Paint", "Chrome", "Glass") else 0.6
        m.diffuse_color = (c[0], c[1], c[2], 1)
    return m


def MI(name):
    return ML.index(name)


def finish(name, bm, smooth_angle=40, uv_scale=1.0):
    """bmesh -> object with ALL materials in ML order (indices = ML.index)."""
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5)
    uvl = bm.loops.layers.uv.get("UVMap") or bm.loops.layers.uv.new("UVMap")
    for f in bm.faces:
        n = f.normal
        ax = max(range(3), key=lambda i: abs(n[i]))
        for l in f.loops:
            co = l.vert.co
            if ax == 0: u, v = co.y, co.z
            elif ax == 1: u, v = co.x, co.z
            else: u, v = co.x, co.y
            l[uvl].uv = (u * uv_scale, v * uv_scale)
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    for m in ML:
        me.materials.append(mat(m))
    for p in me.polygons:
        p.use_smooth = True
    try:
        me.set_sharp_from_angle(angle=math.radians(smooth_angle))
    except Exception as e:
        print("sharp fail", e)
    ob = bpy.data.objects.new(name, me)
    scene.collection.objects.link(ob)
    return ob


def append(dst, src, mi=None, smooth=True):
    vm = {v: dst.verts.new(v.co) for v in src.verts}
    for f in src.faces:
        try:
            nf = dst.faces.new([vm[v] for v in f.verts])
        except ValueError:
            continue
        nf.material_index = f.material_index if mi is None else mi
        nf.smooth = smooth
    src.free()


def frame_rot(a_deg):
    """Unity rotation about +x by a (positive tips +y toward +z). Returns (R,U,F) unity tuples."""
    a = math.radians(a_deg)
    return (1, 0, 0), (0, math.cos(a), math.sin(a)), (0, -math.sin(a), math.cos(a))


def frame_look(fwd, up=(0, 1, 0)):
    f = Vector(fwd).normalized()
    r = Vector(up).cross(f)  # unity LookRotation: x = up x z (left-handed) -> in plain math use cross(up,f)
    r = Vector((f.z * up[1] - f.y * up[2], f.x * up[2] - f.z * up[0], f.y * up[0] - f.x * up[1]))
    # left-handed cross(up, f) == right-handed -(up x f) mirrored; compute explicitly: x = (f.z, 0, -f.x) for up=(0,1,0)
    r = Vector((f.z, 0.0, -f.x)).normalized()
    u = Vector((r.y * f.z - r.z * f.y, r.z * f.x - r.x * f.z, r.x * f.y - r.y * f.x))  # will fix sign below
    u = Vector((0, 1, 0)) - f * f.y
    u.normalize()
    return tuple(r), tuple(u), tuple(f)


def place(bm, center, frame=None):
    """verts are authored in a local unity frame -> unity car space -> blender."""
    R, U, F = frame if frame else ((1, 0, 0), (0, 1, 0), (0, 0, 1))
    c = Vector(center)
    for v in bm.verts:
        x, y, z = v.co
        p = c + Vector(R) * x + Vector(U) * y + Vector(F) * z
        v.co = UV3(p)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return bm


def rbox(size, r=0.02, seg=2, mi=0):
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    for v in bm.verts:
        v.co = Vector((v.co.x * size[0], v.co.y * size[1], v.co.z * size[2]))
    r = min(r, min(size) * 0.49)
    if r > 0.0005:
        bmesh.ops.bevel(bm, geom=list(bm.verts) + list(bm.edges), offset=r, offset_type='OFFSET', segments=seg,
                        profile=0.5, affect='EDGES', clamp_overlap=True)
    for f in bm.faces:
        f.material_index = mi
    return bm


def cyl(radius, depth, seg=24, mi=0, axis='z', r2=None):
    bm = bmesh.new()
    bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=seg, radius1=radius,
                          radius2=radius if r2 is None else r2, depth=depth)
    if axis == 'x':
        bmesh.ops.rotate(bm, verts=bm.verts, cent=(0, 0, 0), matrix=Matrix.Rotation(math.radians(90), 3, 'Y'))
    elif axis == 'y':
        bmesh.ops.rotate(bm, verts=bm.verts, cent=(0, 0, 0), matrix=Matrix.Rotation(math.radians(90), 3, 'X'))
    for f in bm.faces:
        f.material_index = mi
    return bm


def sphere(radius, mi=0, seg=16):
    bm = bmesh.new()
    bmesh.ops.create_uvsphere(bm, u_segments=seg, v_segments=seg // 2, radius=radius)
    for f in bm.faces:
        f.material_index = mi
    return bm


def loft(rings, mi=0, cap=True, closed=True):
    """rings: list of lists of local (x,y,z) points (same count). Faces between consecutive rings."""
    bm = bmesh.new()
    vr = [[bm.verts.new(Vector(p)) for p in ring] for ring in rings]
    n = len(rings[0])
    for a, b in zip(vr[:-1], vr[1:]):
        for i in range(n if closed else n - 1):
            j = (i + 1) % n
            try:
                f = bm.faces.new([a[i], a[j], b[j], b[i]])
                f.material_index = mi
            except ValueError:
                pass
    if cap:
        for ring in (vr[0], vr[-1]):
            try:
                f = bm.faces.new(ring)
                f.material_index = mi
            except ValueError:
                pass
    bm.normal_update()
    return bm


def lathe(profile, seg=40, mi_list=None):
    """profile: list of (radius, x) around the local X axis. mi_list per profile segment."""
    bm = bmesh.new()
    rings = []
    for k in range(seg):
        a = 2 * math.pi * k / seg
        rings.append([bm.verts.new(Vector((x, math.cos(a) * r, math.sin(a) * r))) for r, x in profile])
    for k in range(seg):
        a, b = rings[k], rings[(k + 1) % seg]
        for i in range(len(profile) - 1):
            try:
                f = bm.faces.new([a[i], a[i + 1], b[i + 1], b[i]])
                f.material_index = mi_list[i] if mi_list else 0
            except ValueError:
                pass
    bm.normal_update()
    return bm


def torus(R, r, segR=48, segr=12, mi=0):
    bm = bmesh.new()
    rings = []
    for i in range(segR):
        a = 2 * math.pi * i / segR
        c = Vector((math.cos(a) * R, math.sin(a) * R, 0))
        d = Vector((math.cos(a), math.sin(a), 0))
        rings.append([bm.verts.new(c + d * math.cos(2 * math.pi * j / segr) * r + Vector((0, 0, math.sin(2 * math.pi * j / segr) * r)))
                      for j in range(segr)])
    for i in range(segR):
        a, b = rings[i], rings[(i + 1) % segR]
        for j in range(segr):
            k = (j + 1) % segr
            f = bm.faces.new([a[j], a[k], b[k], b[j]])
            f.material_index = mi
    return bm


def hull(points_unity, mi):
    bm = bmesh.new()
    vs = [bm.verts.new(UV3(p)) for p in points_unity]
    res = bmesh.ops.convex_hull(bm, input=vs)
    junk = [g for g in res["geom_interior"] + res["geom_unused"] if isinstance(g, bmesh.types.BMVert)]
    if junk:
        bmesh.ops.delete(bm, geom=junk, context='VERTS')
    for f in bm.faces:
        f.material_index = mi
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return bm


def obj_from_bm(name, bm):
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    for m in ML:
        me.materials.append(mat(m))
    ob = bpy.data.objects.new(name, me)
    scene.collection.objects.link(ob)
    return ob


def apply_all(ob):
    dg = bpy.context.evaluated_depsgraph_get()
    ev = ob.evaluated_get(dg)
    me = bpy.data.meshes.new_from_object(ev)
    old = ob.data
    ob.modifiers.clear()
    ob.data = me
    bpy.data.meshes.remove(old)


def boolean(target, cutter, op='DIFFERENCE'):
    m = target.modifiers.new("b", 'BOOLEAN')
    m.operation = op
    m.object = cutter
    m.solver = 'EXACT'
    try:
        m.material_mode = 'INDEX'
    except Exception:
        pass
    cutter.hide_render = True
    apply_all(target)
    bpy.data.objects.remove(cutter)


def sweep(path, profile, mi, closed_profile=True):
    """path: unity points; profile: (side, up) offsets. Side = horizontal normal to path tangent."""
    rings = []
    for i, p in enumerate(path):
        a = Vector(path[max(0, i - 1)]); b = Vector(path[min(len(path) - 1, i + 1)])
        t = (b - a).normalized()
        side = Vector((t.z, 0, -t.x)).normalized()
        up = Vector((0, 1, 0))
        rings.append([tuple(UV3(Vector(p) + side * s + up * u)) for s, u in profile])
    return loft(rings, mi, cap=True, closed=closed_profile)


# ================================================================== LOWER BODY (subdivided loft)
def lower_ring(hw, zb, zt, crown):
    half = [(0.0, zb), (hw * 0.80, zb), (hw * 0.97, zb + 0.07), (hw, zb + 0.20), (hw * 1.005, (zb + zt) * 0.5 + 0.06),
            (hw * 0.99, zt - 0.06), (hw * 0.955, zt - 0.005), (hw * 0.6, zt + crown * 0.75), (0.0, zt + crown)]
    ring = half[:]  # bottom centre -> right side -> top centre
    ring += [(-x, y) for x, y in reversed(half[1:-1])]
    return ring

stations = [  # z(forward), hw, y_bottom, y_top(belt/hood), crown
    (-2.24, 0.80, 0.44, 0.96, 0.01), (-2.20, 0.86, 0.36, 0.99, 0.01), (-2.05, 0.885, 0.31, 1.0, 0.01),
    (-1.35, 0.89, 0.29, 1.0, 0.01), (0.0, 0.89, 0.27, 1.0, 0.01), (0.97, 0.885, 0.28, 1.0, 0.012),
    (1.35, 0.88, 0.29, 0.955, 0.03), (1.85, 0.87, 0.31, 0.91, 0.035), (2.12, 0.85, 0.34, 0.87, 0.03),
    (2.22, 0.82, 0.40, 0.84, 0.02), (2.25, 0.74, 0.48, 0.80, 0.01)]
rings = []
for z, hw, yb, yt, cr in stations:
    rings.append([tuple(UV3((x, y, z))) for x, y in lower_ring(hw, yb, yt, cr)])
lower = obj_from_bm("Lower", loft(rings, MI("Paint")))
sub = lower.modifiers.new("s", 'SUBSURF'); sub.levels = 2; sub.render_levels = 2
apply_all(lower)

# ================================================================== CABIN (greenhouse) loft, no subsurf
def cabin_ring(hw_belt, y_top, hw_roof):
    yb = 0.90
    half = [(0.0, yb), (hw_belt, yb), (hw_belt * 0.985, 1.0), (hw_roof + 0.04, y_top - 0.06),
            (hw_roof, y_top - 0.02), (hw_roof * 0.88, y_top - 0.002), (hw_roof * 0.5, y_top + 0.012), (0.0, y_top + 0.015)]
    return half + [(-x, y) for x, y in reversed(half[1:-1])]

def ws_top(z):  # windshield line from (z .97, y 1.02) to (z .38, y 1.47)
    return 1.02 + (0.97 - z) * (0.45 / 0.59)

cab_st = []
for z in (0.97, 0.80, 0.62, 0.45):
    cab_st.append((z, 0.87, ws_top(z), 0.86 - (0.97 - z) * 0.23))
cab_st += [(0.38, 0.87, 1.47, 0.735), (0.30, 0.875, 1.485, 0.73), (0.0, 0.875, 1.495, 0.73), (-1.0, 0.875, 1.495, 0.73),
           (-1.75, 0.875, 1.49, 0.73), (-1.93, 0.87, 1.475, 0.725), (-2.02, 0.865, 1.43, 0.72), (-2.07, 0.86, 1.12, 0.70),
           (-2.08, 0.85, 1.0, 0.70)]
rings = [[tuple(UV3((x, y, z))) for x, y in cabin_ring(hb, yt, hr)] for z, hb, yt, hr in cab_st]
cabin = obj_from_bm("Cabin", loft(rings, MI("Paint")))
boolean(lower, cabin, 'UNION')
body = lower
body.name = "Body"

# ================================================================== CUTTERS
def mirror_x(pts):
    return pts + [(-x, y, z) for x, y, z in pts]

# cabin cavity (material Interior -> reassigned by normal later)
cav = []
for s in (-1, 1):
    cav += [(0.80 * s, 0.42, 0.93), (0.80 * s, 0.975, 0.93), (0.80 * s, 0.42, -2.0), (0.80 * s, 1.0, -2.0),
            (0.70 * s, 1.445, 0.40), (0.70 * s, 1.445, -1.87), (0.76 * s, 1.30, -1.98), (0.76 * s, 1.20, 0.55)]
cavity = obj_from_bm("Cav", hull(cav, MI("Interior")))
boolean(body, cavity)

# wheel houses inside the cabin for the rear wheels (union), then arches (difference)
for s in (-1, 1):
    wh = obj_from_bm("WH", hull([(s * xx, yy, zz) for xx in (0.6, 0.86) for yy in (0.40, 0.80) for zz in (-1.85, -0.85)], MI("Interior")))
    boolean(body, wh, 'UNION')
arches = bmesh.new()
for zc in (1.35, -1.35):
    for s in (-1, 1):
        c = cyl(0.43, 0.40, 40, MI("WheelWell"), axis='x')
        place(c, (s * 0.88, 0.33, zc))
        append(arches, c)
boolean(body, obj_from_bm("Arch", arches))

# windows
win = bmesh.new()
def side_window(poly_zy, s):
    pts = []
    for z, y in poly_zy:
        xin = 0.845 - (y - 1.04) * 0.23
        pts += [(s * (xin - 0.25), y, z), (s * (xin + 0.30), y, z)]
    return hull(pts, MI("Rubber"))
for s in (-1, 1):
    append(win, side_window([(0.87, 1.045), (0.40, 1.415), (-0.34, 1.425), (-0.34, 1.045)], s))
    append(win, side_window([(-0.47, 1.045), (-0.47, 1.425), (-1.20, 1.425), (-1.20, 1.045)], s))
    append(win, side_window([(-1.32, 1.045), (-1.32, 1.425), (-1.86, 1.42), (-1.96, 1.045)], s))
# windshield
n = Vector((0, 0.59, 0.45)).normalized()  # unity (y,z) normal of windshield, pointing up/forward
ws = []
for (x, y, z) in [(-0.76, 1.055, 0.925), (0.76, 1.055, 0.925), (-0.665, 1.44, 0.415), (0.665, 1.44, 0.415)]:
    for d in (-0.2, 0.2):
        ws.append((x, y + n.y * d, z + n.z * d))
append(win, hull(ws, MI("Rubber")))
# tailgate window
append(win, hull([(x, y, z) for x in (-0.68, 0.68) for y in (1.09, 1.41) for z in (-1.80, -2.4)], MI("Rubber")))
boolean(body, obj_from_bm("Win", win))

# panel gaps (shallow grooves on the outer skin)
gaps = bmesh.new()
for s in (-1, 1):
    for z0 in (0.95, -0.40, -1.26):
        append(gaps, hull([(s * x, y, z) for x in (0.865, 1.0) for y in (0.33, 0.995) for z in (z0 - 0.003, z0 + 0.003)], MI("BlackTrim")))
    append(gaps, hull([(s * x, y, z) for x in (0.865, 1.0) for y in (0.335, 0.342) for z in (-1.26, 0.95)], MI("BlackTrim")))
append(gaps, hull([(x, y, z) for x in (-0.86, 0.86) for y in (0.97, 1.2) for z in (0.985, 0.991)], MI("BlackTrim")))
for s in (-1, 1):
    append(gaps, hull([(s * x, y, z) for x in (0.815, 0.821) for y in (0.88, 1.2) for z in (0.99, 2.3)], MI("BlackTrim")))
append(gaps, hull([(x, y, z) for x in (-0.84, 0.84) for y in (0.5, 1.5) for z in (-2.20, -2.206)], MI("BlackTrim")))
boolean(body, obj_from_bm("Gaps", gaps))

# reassign cavity faces by orientation
bm = bmesh.new(); bm.from_mesh(body.data)
bm.normal_update()
for f in bm.faces:
    c = f.calc_center_median(); n = f.normal  # blender coords: x, y(fwd), z(up)
    inside = abs(c.x) < 0.79 and -1.97 < c.y < 0.88 and 0.41 < c.z < 1.44
    if f.material_index != MI("Interior") and not (inside and f.material_index == MI("Paint")):
        continue
    if n.z < -0.6 and c.z > 1.3:
        f.material_index = MI("Headliner")
    elif n.z > 0.6 and c.z < 0.5:
        f.material_index = MI("Carpet")
    elif abs(n.x) > 0.6 and c.z < 1.02 and c.z > 0.45:
        f.material_index = MI("DoorCard")
    elif c.z < 0.5:
        f.material_index = MI("Carpet")
    else:
        f.material_index = MI("Trim")
body_bm = bm

# ================================================================== EXTERIOR DETAIL PARTS
def add(bm_part, center, frame=None, target=None):
    place(bm_part, center, frame)
    append(target if target is not None else body_bm, bm_part)

# headlight housings (chrome bezel + reflector bowl), grille
for s in (-1, 1):
    add(rbox((0.34, 0.19, 0.06), 0.02, 2, MI("Chrome")), (s * 0.60, 0.70, 2.225))
    add(rbox((0.30, 0.155, 0.04), 0.015, 2, MI("Reflector")), (s * 0.60, 0.70, 2.245))
    add(rbox((0.10, 0.05, 0.03), 0.01, 2, MI("Amber")), (s * 0.80, 0.56, 2.215))  # indicator
add(rbox((0.78, 0.22, 0.06), 0.02, 2, MI("Chrome")), (0, 0.69, 2.225))
add(rbox((0.72, 0.17, 0.06), 0.01, 1, MI("BlackTrim")), (0, 0.69, 2.235))
for i in range(6):
    add(rbox((0.72, 0.012, 0.02), 0.004, 1, MI("Chrome")), (0, 0.62 + i * 0.028, 2.262))
add(rbox((0.012, 0.17, 0.02), 0.004, 1, MI("Chrome")), (0, 0.69, 2.263))

# bumpers: chrome bar wrapping around the ends + rubber strip
def bumper(zf, sign):
    path = []
    for i in range(13):
        t = -1 + 2 * i / 12
        x = t * 0.86
        z = zf + sign * (-(abs(t) ** 4) * 0.20)
        path.append((x, 0, z))
    prof = [(-0.05, 0.40), (0.03, 0.40), (0.06, 0.44), (0.065, 0.52), (0.04, 0.565), (-0.05, 0.57)]
    if sign < 0:
        prof = [(-s_, u) for s_, u in prof][::-1]
    append(body_bm, sweep(path, prof, MI("Chrome")))
    prof2 = [(0.055, 0.475), (0.075, 0.48), (0.08, 0.50), (0.075, 0.52), (0.055, 0.525)]
    if sign < 0:
        prof2 = [(-s_, u) for s_, u in prof2][::-1]
    append(body_bm, sweep(path, prof2, MI("Rubber")))
bumper(2.27, 1)
bumper(-2.27, -1)
# plates
add(rbox((0.52, 0.11, 0.012), 0.005, 1, MI("Plate")), (0, 0.43, 2.30))
add(rbox((0.52, 0.11, 0.012), 0.005, 1, MI("Plate")), (0, 0.70, -2.245))
# tail light housings (black) + small amber
for s in (-1, 1):
    add(rbox((0.20, 0.36, 0.04), 0.02, 2, MI("BlackTrim")), (s * 0.72, 0.78, -2.235))
    add(rbox((0.16, 0.07, 0.02), 0.008, 1, MI("Amber")), (s * 0.72, 0.555, -2.245))
    # side marker
    add(rbox((0.012, 0.035, 0.09), 0.005, 1, MI("Amber")), (s * 0.889, 0.72, 2.0))
    add(rbox((0.012, 0.035, 0.09), 0.005, 1, MI("TailLens")), (s * 0.892, 0.75, -2.05))
# chrome belt strip + window trim + door handles + rocker trim
for s in (-1, 1):
    path = [(s * 0.873, 1.002, z) for z in (0.96, 0.0, -1.0, -1.97)]
    append(body_bm, sweep(path, [(-0.006, -0.008), (0.006, -0.008), (0.006, 0.006), (-0.006, 0.006)], MI("Chrome")))
    for zc in (0.32, -0.86):
        add(rbox((0.025, 0.03, 0.16), 0.01, 2, MI("Chrome")), (s * 0.898, 0.92, zc))
    # roof rails
    for zz in (0.15, -1.80):
        add(rbox((0.04, 0.05, 0.08), 0.01, 1, MI("BlackTrim")), (s * 0.58, 1.52, zz))
    path = [(s * 0.58, 1.555, z) for z in (0.20, -0.8, -1.85)]
    append(body_bm, sweep(path, [(-0.017, -0.012), (0.017, -0.012), (0.017, 0.012), (-0.017, 0.012)], MI("Chrome")))
# exhaust, antenna
add(cyl(0.03, 0.25, 12, MI("Rim"), axis='z'), (0.5, 0.33, -2.2))
add(cyl(0.003, 0.75, 6, MI("Chrome"), axis='y'), (0.80, 1.31, 1.7))
# wipers (parked on the cowl)
for px in (-0.50, 0.05):
    add(rbox((0.06, 0.03, 0.04), 0.01, 1, MI("BlackTrim")), (px, 1.03, 0.965))
    add(rbox((0.48, 0.012, 0.018), 0.004, 1, MI("BlackTrim")), (px + 0.24, 1.045, 0.935))
    add(rbox((0.50, 0.01, 0.012), 0.003, 1, MI("Rubber")), (px + 0.26, 1.04, 0.925))
# side-mirror housings + stalks (match Mirrors.cs quad poses)
HEAD = Vector((-0.38, 1.22, -0.05))
for qp, sz in (((-0.98, 1.03, 0.85), (0.2, 0.14)), ((0.97, 1.03, 1.12), (0.2, 0.14))):
    q = Vector(qp)
    fr = frame_look(q - HEAD)
    add(rbox((sz[0] + 0.035, sz[1] + 0.035, 0.075), 0.03, 3, MI("Paint")), tuple(q + Vector(fr[2]) * 0.042), fr)
    add(rbox((sz[0] + 0.02, sz[1] + 0.02, 0.012), 0.006, 1, MI("BlackTrim")), tuple(q + Vector(fr[2]) * 0.004), fr)
    sgn = 1 if q.x > 0 else -1
    a = Vector((sgn * 0.86, 0.99, q.z - 0.06 * (1 if sgn < 0 else 1)))
    b = q + Vector(fr[2]) * 0.05 + Vector((-sgn * 0.06, -0.04, 0))
    mid = (a + b) * 0.5
    d = b - a
    add(rbox((abs(d.x) + 0.04, 0.04, 0.07), 0.015, 2, MI("BlackTrim")), tuple(mid))
# rear-view mirror housing + stem
q = Vector((0.02, 1.37, 0.5)); fr = frame_look(q - HEAD)
add(rbox((0.29, 0.105, 0.04), 0.02, 3, MI("Trim")), tuple(q + Vector(fr[2]) * 0.024), fr)
add(cyl(0.008, 0.08, 8, MI("Trim"), axis='y'), (0.02, 1.43, 0.47))
add(rbox((0.06, 0.012, 0.05), 0.005, 1, MI("Trim")), (0.02, 1.468, 0.44))

# ================================================================== INTERIOR
# dashboard: loft across x of a side profile (z, y)
dprof = [(0.975, 1.0), (0.82, 1.045), (0.66, 1.055), (0.575, 1.04), (0.535, 1.0), (0.53, 0.90), (0.56, 0.76),
         (0.64, 0.64), (0.84, 0.58), (0.975, 0.62)]
rings = []
for x in (-0.80, -0.78, -0.6, -0.3, 0.0, 0.3, 0.6, 0.78, 0.80):
    sh = 0.0 if abs(x) < 0.79 else 0.02
    rings.append([tuple(UV3((x, y - sh, z + sh))) for z, y in dprof])
dash = obj_from_bm("Dash", loft(rings, MI("Dash")))
sub = dash.modifiers.new("s", 'SUBSURF'); sub.levels = 2
apply_all(dash)
dbm = bmesh.new(); dbm.from_mesh(dash.data); bpy.data.objects.remove(dash)
append(body_bm, dbm)
# dash top crash pad seam (slightly raised, darker leather grain is in the material)
add(rbox((1.50, 0.012, 0.03), 0.005, 1, MI("Trim")), (0, 1.052, 0.585))
# instrument cluster plate + binnacle visor (driver side)
CL = (-0.38, 1.035, 0.548)
fr10 = frame_rot(10)
add(rbox((0.42, 0.15, 0.02), 0.01, 2, MI("Trim")), CL, fr10)
vis = []
for x in (-0.22, -0.21, -0.1, 0.0, 0.1, 0.21, 0.22):
    sh = 0.0 if abs(x) < 0.215 else 0.012
    ring = []
    for u, f in [(0.06, 0.015), (0.098 - sh, 0.0), (0.104 - sh, -0.045 + sh), (0.094 - sh, -0.09 + sh), (0.082, -0.09 + sh),
                 (0.088, -0.045), (0.083, -0.004), (0.06, 0.004)]:
        ring.append((x, u, f))
    rings_l = ring
    vis.append(rings_l)
vb = loft(vis, MI("Dash"))
place(vb, CL, fr10); append(body_bm, vb)
# chrome bezels around the two gauges (C# draws faces/needles at x = -0.465 / -0.295)
for gx in (-0.085, 0.085):
    t = torus(0.058, 0.005, 32, 6, MI("Chrome"))
    R, U, F = fr10
    place(t, tuple(Vector(CL) + Vector(R) * gx + Vector(F) * -0.012), fr10)
    append(body_bm, t)
# warning-light strip between the gauges
add(rbox((0.05, 0.09, 0.006), 0.003, 1, MI("Dash")), tuple(Vector(CL) + Vector(fr10[2]) * -0.012), fr10)
# steering column shroud
frc = frame_rot(25)
add(rbox((0.08, 0.08, 0.24), 0.03, 3, MI("Trim")), tuple(Vector((-0.38, 1.0, 0.42)) + Vector(frc[2]) * 0.17), frc)
add(rbox((0.012, 0.012, 0.13), 0.005, 1, MI("Trim")), tuple(Vector((-0.38, 1.0, 0.42)) + Vector(frc[2]) * 0.10 + Vector((-0.09, 0.02, 0))), frc)
# centre stack: radio, climate, vents
add(rbox((0.30, 0.30, 0.06), 0.02, 2, MI("Dash")), (0.0, 0.86, 0.545))
add(rbox((0.22, 0.06, 0.03), 0.008, 2, MI("BlackTrim")), (0.0, 0.93, 0.515))
add(rbox((0.08, 0.022, 0.006), 0.002, 1, MI("Display")), (0.0, 0.935, 0.499))
for kx in (-0.085, 0.085):
    add(cyl(0.013, 0.018, 16, MI("Chrome"), axis='z'), (kx, 0.93, 0.497))
add(rbox((0.20, 0.05, 0.025), 0.008, 2, MI("BlackTrim")), (0.0, 0.84, 0.52))
for kx in (-0.06, 0.0, 0.06):
    add(cyl(0.012, 0.02, 16, MI("Chrome"), axis='z'), (kx, 0.84, 0.503))
for vx in (-0.62, -0.07, 0.07, 0.62):
    add(rbox((0.12, 0.05, 0.03), 0.008, 2, MI("BlackTrim")), (vx, 0.995, 0.545))
    for i in range(4):
        add(rbox((0.11, 0.004, 0.02), 0.001, 1, MI("Trim")), (vx, 0.98 + i * 0.01, 0.528))
# glovebox outline
add(rbox((0.42, 0.13, 0.012), 0.01, 2, MI("Dash")), (0.40, 0.84, 0.535))
add(rbox((0.06, 0.015, 0.012), 0.004, 1, MI("Chrome")), (0.40, 0.89, 0.528))
# console + shifter + handbrake
add(rbox((0.24, 0.22, 0.95), 0.04, 3, MI("Dash")), (0.0, 0.53, 0.05))
add(rbox((0.20, 0.02, 0.30), 0.01, 2, MI("BlackTrim")), (0.0, 0.645, 0.25))
add(cyl(0.008, 0.20, 10, MI("Chrome"), axis='y'), (0.0, 0.74, 0.25))
add(sphere(0.025, MI("BlackTrim")), (0.0, 0.85, 0.25))
add(rbox((0.035, 0.03, 0.22), 0.01, 2, MI("BlackTrim")), (0.0, 0.69, -0.12), frame_rot(-15))
# pedals
for px, w in ((-0.56, 0.05), (-0.44, 0.09), (-0.28, 0.06)):
    add(rbox((w, 0.09, 0.015), 0.006, 1, MI("Rubber")), (px, 0.56, 0.80), frame_rot(-25))
# seats
def seat(xc):
    add(rbox((0.50, 0.12, 0.52), 0.05, 3, MI("Leather")), (xc, 0.545, -0.17), frame_rot(-4))
    add(rbox((0.30, 0.03, 0.44), 0.012, 2, MI("Fabric")), (xc, 0.612, -0.16), frame_rot(-4))
    for s in (-1, 1):
        add(rbox((0.09, 0.13, 0.48), 0.04, 3, MI("Leather")), (xc + s * 0.21, 0.60, -0.18), frame_rot(-4))
    fb = frame_rot(-14)
    bc = Vector((xc, 0.90, -0.47))
    add(rbox((0.50, 0.62, 0.13), 0.05, 3, MI("Leather")), tuple(bc), fb)
    add(rbox((0.30, 0.52, 0.03), 0.012, 2, MI("Fabric")), tuple(bc + Vector(fb[2]) * 0.068), fb)
    for s in (-1, 1):
        add(rbox((0.09, 0.58, 0.16), 0.04, 3, MI("Leather")), tuple(bc + Vector((s * 0.21, 0, 0)) + Vector(fb[2]) * 0.03), fb)
    hc = bc + Vector(fb[1]) * 0.43
    add(rbox((0.27, 0.17, 0.10), 0.04, 3, MI("Leather")), tuple(hc), fb)
    for s in (-1, 1):
        add(cyl(0.006, 0.10, 8, MI("Chrome"), axis='y'), tuple(bc + Vector(fb[1]) * 0.33 + Vector((s * 0.08, 0, 0))), fb)
seat(-0.38)
seat(0.38)
fr = frame_rot(-4)
add(rbox((1.24, 0.14, 0.50), 0.05, 3, MI("Leather")), (0, 0.56, -1.20), fr)
for s in (-1, 1):
    add(rbox((0.50, 0.03, 0.42), 0.012, 2, MI("Fabric")), (s * 0.30, 0.635, -1.19), fr)
fb = frame_rot(-17)
add(rbox((1.24, 0.56, 0.12), 0.05, 3, MI("Leather")), (0, 0.86, -1.50), fb)
for s in (-1, 1):
    add(rbox((0.50, 0.46, 0.03), 0.012, 2, MI("Fabric")), tuple(Vector((s * 0.30, 0.86, -1.50)) + Vector(fb[2]) * 0.062), fb)
# door furniture: armrests, pulls, upper trim cap, window cranks, speaker grilles
for s in (-1, 1):
    for zc, ln in ((0.25, 0.48), (-0.82, 0.40)):
        add(rbox((0.08, 0.06, ln), 0.025, 2, MI("DoorCard")), (s * 0.765, 0.84, zc))
        add(rbox((0.02, 0.03, 0.08), 0.008, 1, MI("Chrome")), (s * 0.785, 0.93, zc + ln * 0.35))
        add(cyl(0.05, 0.012, 18, MI("BlackTrim"), axis='x'), (s * 0.795, 0.60, zc + ln * 0.3))
        add(cyl(0.012, 0.04, 8, MI("Chrome"), axis='x'), (s * 0.78, 0.74, zc - ln * 0.25))
    add(rbox((0.05, 0.03, 2.85), 0.012, 2, MI("Trim")), (s * 0.79, 0.985, -0.52))
# sun visors, dome light
for s in (-1, 1):
    add(rbox((0.38, 0.018, 0.17), 0.008, 2, MI("Headliner")), (s * 0.38, 1.425, 0.33))
add(rbox((0.13, 0.02, 0.07), 0.008, 2, MI("Trim")), (0, 1.438, -0.45))

# ================================================================== write Body
for f in body_bm.faces:
    f.smooth = True
body.data.materials.clear()
bpy.data.objects.remove(body)
BODY = finish("Body", body_bm, smooth_angle=38)

# ================================================================== Glass (single-sided quads, material is double sided)
g = bmesh.new()
def quad(pts, mi=MI("Glass")):
    vs = [g.verts.new(UV3(p)) for p in pts]
    f = g.faces.new(vs); f.material_index = mi
ws_pts = [(-0.775, 1.045, 0.935), (0.775, 1.045, 0.935), (0.68, 1.445, 0.41), (-0.68, 1.445, 0.41)]
# curved windshield: subdivide across x with slight crown
cols = 12
for i in range(cols):
    t0, t1 = i / cols, (i + 1) / cols
    def p(t, bot):
        a, b = (ws_pts[0], ws_pts[1]) if bot else (ws_pts[3], ws_pts[2])
        x = a[0] + (b[0] - a[0]) * t
        bow = (1 - (2 * t - 1) ** 2) * 0.025
        return (x, a[1] + n.y * bow - 0.004, a[2] + n.z * bow - 0.012)
    quad([p(t0, True), p(t1, True), p(t1, False), p(t0, False)])
def side_glass(poly, s):
    pts = []
    for z, y in poly:
        pts.append((s * (0.845 - (y - 1.04) * 0.23 - 0.015), y, z))
    quad(pts if s > 0 else pts[::-1])
for s in (-1, 1):
    side_glass([(0.88, 1.035), (0.405, 1.43), (-0.345, 1.435), (-0.345, 1.035)], s)
    side_glass([(-0.465, 1.035), (-0.465, 1.435), (-1.205, 1.435), (-1.205, 1.035)], s)
    side_glass([(-1.315, 1.035), (-1.315, 1.43), (-1.865, 1.425), (-1.965, 1.035)], s)
quad([(-0.69, 1.08, -2.065), (0.69, 1.08, -2.065), (0.69, 1.42, -2.015), (-0.69, 1.42, -2.015)])
GLASS = finish("Glass", g)

# ================================================================== lenses (separate renderers: toggled / swapped by C#)
for s, nm in ((-1, "L"), (1, "R")):
    hb = rbox((0.29, 0.145, 0.03), 0.012, 2, MI("HeadLens")); place(hb, (s * 0.60, 0.70, 2.262))
    finish("HeadLens_" + nm, hb)
    tb = rbox((0.165, 0.26, 0.03), 0.012, 2, MI("TailLens")); place(tb, (s * 0.72, 0.83, -2.255))
    finish("TailLens_" + nm, tb)

# ================================================================== Wheel (front-right, outer face +x)
W = (0.80, 0.34, 1.35)
tire_prof = [(0.185, -0.098), (0.25, -0.104), (0.31, -0.100), (0.333, -0.085), (0.342, -0.06), (0.342, -0.03),
             (0.336, -0.022), (0.342, -0.014), (0.342, 0.014), (0.336, 0.022), (0.342, 0.03), (0.342, 0.06), (0.333, 0.085),
             (0.31, 0.100), (0.25, 0.104), (0.185, 0.098)]
wb = lathe(tire_prof, 48, [MI("Tire")] * (len(tire_prof) - 1))
rim_prof = [(0.185, 0.098), (0.19, 0.085), (0.178, 0.07), (0.16, 0.065), (0.14, 0.072), (0.10, 0.08), (0.06, 0.088),
            (0.03, 0.092), (0.0, 0.093)]
mis = [MI("Rim"), MI("Rim"), MI("Rim"), MI("Chrome"), MI("Chrome"), MI("Chrome"), MI("Chrome"), MI("Chrome")]
append(wb, lathe(rim_prof, 48, mis))
inner = [(0.185, -0.098), (0.17, -0.06), (0.17, 0.05), (0.0, 0.05)]
append(wb, lathe(inner, 32, [MI("Rim")] * 3))
for k in range(5):  # lug nuts
    a = 2 * math.pi * k / 5
    c = cyl(0.009, 0.02, 6, MI("Chrome"), axis='x')
    bmesh.ops.translate(c, verts=c.verts, vec=(0.098, math.cos(a) * 0.045, math.sin(a) * 0.045))
    append(wb, c)
for v in wb.verts:  # lathe is around blender X already in a (x, y, z) local frame -> to car position
    v.co = Vector((v.co.x + W[0], v.co.y + W[2], v.co.z + W[1]))
bmesh.ops.recalc_face_normals(wb, faces=wb.faces)
finish("Wheel", wb, smooth_angle=50)

# ================================================================== Steering wheel (centre at column pivot)
SW = (-0.38, 1.0, 0.42)
swb = bmesh.new()
t = torus(0.185, 0.017, 56, 12, MI("Leather"))  # in local XY plane, axis Z
append(swb, t)
hubc = cyl(0.055, 0.05, 24, MI("Trim"), axis='z'); bmesh.ops.translate(hubc, verts=hubc.verts, vec=(0, 0, 0.03)); append(swb, hubc)
pad = rbox((0.13, 0.09, 0.03), 0.014, 3, MI("Leather")); bmesh.ops.translate(pad, verts=pad.verts, vec=(0, -0.005, 0.0)); append(swb, pad)
for ang in (0, 180, 270):
    a = math.radians(ang)
    sp = rbox((0.14, 0.035, 0.012), 0.005, 1, MI("Trim"))
    bmesh.ops.rotate(sp, verts=sp.verts, cent=(0, 0, 0), matrix=Matrix.Rotation(a, 3, 'Z'))
    bmesh.ops.translate(sp, verts=sp.verts, vec=(math.cos(a) * 0.115, math.sin(a) * 0.115, 0.012))
    append(swb, sp)
place(swb, SW, frame_rot(25))
finish("SteeringWheel", swb, smooth_angle=60)

# ================================================================== markers
for nm, p in (("M_Origin", (0, 0, 0)), ("M_Right", (1, 0, 0)), ("M_Up", (0, 1, 0)), ("M_Front", (0, 0, 1))):
    e = bpy.data.objects.new(nm, None)
    e.location = UV3(p)
    scene.collection.objects.link(e)

tris = sum(len(o.data.polygons) for o in scene.objects if o.type == 'MESH')
print("[car] objects:", [o.name for o in scene.objects], "faces:", tris)

fbx = os.path.join(OUT, "Car.fbx")
bpy.ops.export_scene.fbx(filepath=fbx, use_selection=False, object_types={'MESH', 'EMPTY'}, apply_unit_scale=True,
                         apply_scale_options='FBX_SCALE_UNITS', axis_forward='-Z', axis_up='Y', bake_space_transform=True,
                         mesh_smooth_type='FACE', use_mesh_modifiers=True, add_leaf_bones=False, path_mode='STRIP',
                         embed_textures=False)
print("[car] exported", fbx)

if PREVIEW:
    def cam(name, loc, look_at, lens=18):
        c = bpy.data.cameras.new(name); c.lens = lens; c.clip_start = 0.02
        o = bpy.data.objects.new(name, c); scene.collection.objects.link(o)
        o.location = UV3(loc)
        d = UV3(look_at) - o.location
        o.rotation_euler = d.to_track_quat('-Z', 'Y').to_euler()
        return o
    scene.render.engine = 'BLENDER_WORKBENCH'
    scene.display.shading.light = 'STUDIO'
    scene.display.shading.color_type = 'MATERIAL'
    scene.display.shading.show_shadows = False
    scene.display.shading.show_cavity = True
    scene.render.resolution_x = 1000; scene.render.resolution_y = 600
    w = bpy.data.worlds.new("w"); scene.world = w
    GLASS.hide_render = True
    for nm, loc, at, lens in (("drv", (-0.38, 1.22, -0.05), (-0.38, 1.12, 2.0), 16), ("ext", (3.6, 1.7, 4.2), (0, 0.7, 0), 30),
                              ("rear", (-3.0, 1.6, -4.4), (0, 0.8, 0), 30), ("side", (0.2, 1.35, -0.6), (-0.9, 0.8, 0.6), 14)):
        scene.camera = cam(nm, loc, at, lens)
        scene.render.filepath = os.path.join(os.environ.get("PREV_DIR", OUT), "preview_" + nm + ".png")
        bpy.ops.render.render(write_still=True)
    print("[car] previews written")
