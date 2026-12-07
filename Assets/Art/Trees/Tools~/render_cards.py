import bpy, sys, math, mathutils, os
argv = sys.argv[sys.argv.index("--")+1:]
fbx, texdir, out, prefix = argv[0], argv[1], argv[2], argv[3]
res = int(argv[4]) if len(argv) > 4 else 1024
os.makedirs(out, exist_ok=True)
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=fbx)
sc = bpy.context.scene
sc.render.engine = 'CYCLES'
sc.cycles.samples = 24
sc.cycles.use_denoising = False
sc.render.film_transparent = True
sc.render.resolution_x = res; sc.render.resolution_y = res
sc.render.image_settings.file_format = 'PNG'
sc.render.image_settings.color_mode = 'RGBA'
sc.view_settings.view_transform = 'Standard'
sc.cycles.max_bounces = 0
sc.cycles.transparent_max_bounces = 32
try:
    sc.cycles.device = 'GPU'
    prefs = bpy.context.preferences.addons['cycles'].preferences
    for t in ('OPTIX', 'CUDA'):
        try:
            prefs.compute_device_type = t; prefs.get_devices()
            for d in prefs.devices: d.use = True
            break
        except Exception: pass
except Exception as e: print("gpu fail", e)

def find_tex(key, kind):
    for f in os.listdir(texdir):
        if key in f and ("_%s_" % kind) in f and f.endswith(".png") and "withalpha" not in f:
            return os.path.join(texdir, f)
    return None

# build two material variants per source material: albedo (emission) and normal (emission of camera-space normal)
def make_mats(src):
    key = src.name
    diff = find_tex(key, "diff"); alpha = find_tex(key, "alpha")
    res = {}
    for mode in ("alb", "nrm"):
        m = bpy.data.materials.new(key + "_" + mode); m.use_nodes = True
        nt = m.node_tree; nt.nodes.clear()
        o = nt.nodes.new("ShaderNodeOutputMaterial")
        em = nt.nodes.new("ShaderNodeEmission")
        tr = nt.nodes.new("ShaderNodeBsdfTransparent")
        mix = nt.nodes.new("ShaderNodeMixShader")
        nt.links.new(tr.outputs[0], mix.inputs[1]); nt.links.new(em.outputs[0], mix.inputs[2])
        nt.links.new(mix.outputs[0], o.inputs[0])
        if alpha:
            ta = nt.nodes.new("ShaderNodeTexImage"); ta.image = bpy.data.images.load(alpha); ta.image.colorspace_settings.name = 'Non-Color'
            gt = nt.nodes.new("ShaderNodeMath"); gt.operation = 'GREATER_THAN'; gt.inputs[1].default_value = 0.5
            nt.links.new(ta.outputs[0], gt.inputs[0]); nt.links.new(gt.outputs[0], mix.inputs[0])
        else:
            mix.inputs[0].default_value = 1.0
        if mode == "alb":
            if diff:
                td = nt.nodes.new("ShaderNodeTexImage"); td.image = bpy.data.images.load(diff)
                nt.links.new(td.outputs[0], em.inputs[0])
        else:
            g = nt.nodes.new("ShaderNodeNewGeometry")
            vt = nt.nodes.new("ShaderNodeVectorTransform"); vt.vector_type = 'NORMAL'; vt.convert_from = 'WORLD'; vt.convert_to = 'CAMERA'
            nt.links.new(g.outputs['Normal'], vt.inputs[0])
            # camera space: +x right, +y up, -z toward viewer? (camera looks down -z) -> normal facing camera has +z
            sc_ = nt.nodes.new("ShaderNodeVectorMath"); sc_.operation = 'MULTIPLY_ADD'
            sc_.inputs[1].default_value = (0.5, 0.5, 0.5); sc_.inputs[2].default_value = (0.5, 0.5, 0.5)
            # flip z so facing normals are blue-ish (camera space in Blender: camera looks along -Z, facing normal = +Z)
            nt.links.new(vt.outputs[0], sc_.inputs[0])
            nt.links.new(sc_.outputs[0], em.inputs[0])
        res[mode] = m
    return res

meshes = [o for o in sc.objects if o.type == 'MESH']
cache = {}
for o in meshes:
    for i, m in enumerate(o.data.materials):
        if m.name not in cache: cache[m.name] = make_mats(m)

cam_data = bpy.data.cameras.new("cam"); cam_data.type = 'ORTHO'
cam = bpy.data.objects.new("cam", cam_data); sc.collection.objects.link(cam); sc.camera = cam

def set_mode(mode):
    for o in meshes:
        for i, slot in enumerate(o.material_slots):
            base = slot.material.name.rsplit("_", 1)[0] if slot.material.name.endswith(("_alb", "_nrm")) else slot.material.name
            slot.material = cache[base][mode]

for o in meshes:
    for other in meshes: other.hide_render = (other is not o)
    bb = [o.matrix_world @ mathutils.Vector(c) for c in o.bound_box]
    mn = mathutils.Vector([min(v[i] for v in bb) for i in range(3)]); mx = mathutils.Vector([max(v[i] for v in bb) for i in range(3)])
    ctr = (mn + mx) / 2; size = mx - mn
    views = {
        "top": (mathutils.Vector((ctr.x, ctr.y, mx.z + 5)), mathutils.Euler((0, 0, 0)), max(size.x, size.y)),
        "side": (mathutils.Vector((ctr.x, mn.y - 5, ctr.z)), mathutils.Euler((math.radians(90), 0, 0)), max(size.x, size.z)),
    }
    for vn, (pos, rot, ext) in views.items():
        cam.location = pos; cam.rotation_euler = rot; cam_data.ortho_scale = ext * 1.02
        for mode in ("alb", "nrm"):
            set_mode(mode)
            sc.render.filepath = os.path.join(out, "%s_%s_%s_%s.png" % (prefix, o.name, vn, mode))
            bpy.ops.render.render(write_still=True)
            print("WROTE", sc.render.filepath, "size", tuple(round(s, 3) for s in size))
