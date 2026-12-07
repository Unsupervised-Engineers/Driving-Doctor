# Blender (headless) script: decimates Poly Haven forest-debris scans into game LODs + converts maps.
# usage: blender -b --factory-startup --python process_debris.py -- <src_dir_with_fbx_and_textures> <out_dir> <name> <lod0_tris> <lod1_tris>
import bpy, sys, os, mathutils, numpy as np
argv = sys.argv[sys.argv.index("--")+1:]
src, out, name, t0, t1 = argv[0], argv[1], argv[2], int(argv[3]), int(argv[4])
os.makedirs(out, exist_ok=True)
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=os.path.join(src, name + ".fbx"))
meshes = [o for o in bpy.context.scene.objects if o.type == 'MESH']

def tris(o): return sum(len(p.vertices) - 2 for p in o.data.polygons)

def lod(o, target, suffix):
    c = o.copy(); c.data = o.data.copy(); bpy.context.scene.collection.objects.link(c)
    c.name = o.name + suffix
    ratio = min(1.0, target / max(1, tris(o)))
    if ratio < 1.0:
        m = c.modifiers.new("dec", 'DECIMATE'); m.decimate_type = 'COLLAPSE'; m.ratio = ratio
        bpy.context.view_layer.objects.active = c
        bpy.ops.object.select_all(action='DESELECT'); c.select_set(True)
        bpy.ops.object.modifier_apply(modifier="dec")
    return c

for o in meshes:
    # bake transform, move origin to bottom-centre
    bpy.ops.object.select_all(action='DESELECT'); o.select_set(True); bpy.context.view_layer.objects.active = o
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    vs = [v.co for v in o.data.vertices]
    mn = mathutils.Vector([min(v[i] for v in vs) for i in range(3)]); mx = mathutils.Vector([max(v[i] for v in vs) for i in range(3)])
    off = mathutils.Vector(((mn.x + mx.x) / 2, (mn.y + mx.y) / 2, mn.z))
    for v in o.data.vertices: v.co -= off
    o.location = (0, 0, 0)
    l0 = lod(o, t0, "_LOD0"); l1 = lod(o, t1, "_LOD1")
    bpy.ops.object.select_all(action='DESELECT'); l0.select_set(True); l1.select_set(True)
    fp = os.path.join(out, o.name + ".fbx")
    bpy.ops.export_scene.fbx(filepath=fp, use_selection=True, apply_scale_options='FBX_SCALE_UNITS', axis_forward='-Z', axis_up='Y',
                             bake_space_transform=True, mesh_smooth_type='FACE', path_mode='STRIP', embed_textures=False, add_leaf_bones=False)
    print("EXPORT", fp, "tris", tris(o), "->", tris(l0), tris(l1), "size", tuple(round(x, 3) for x in (mx - mn)))

# textures: diffuse copy, normal -> png, roughness -> HDRP mask (R metal 0, G AO 1, B detail 1, A smoothness)
tdir = os.path.join(src, "textures")
def load_px(path):
    im = bpy.data.images.load(path); im.colorspace_settings.name = 'Non-Color'
    w, h = im.size; a = np.empty(w * h * 4, dtype=np.float32); im.pixels.foreach_get(a)
    return a.reshape(h, w, 4), w, h
def save_px(arr, w, h, path):
    im = bpy.data.images.new(os.path.basename(path), w, h, alpha=True, float_buffer=False)
    im.colorspace_settings.name = 'Non-Color'
    im.pixels.foreach_set(arr.astype(np.float32).ravel()); im.filepath_raw = path; im.file_format = 'PNG'; im.save()
for f in sorted(os.listdir(tdir)):
    p = os.path.join(tdir, f); stem = f.rsplit(".", 1)[0]
    if "_diff_" in f:
        import shutil; shutil.copy(p, os.path.join(out, f)); print("TEX", f)
    elif "_nor_gl_" in f:
        a, w, h = load_px(p); a[..., 3] = 1; save_px(np.clip(a, 0, 1), w, h, os.path.join(out, stem + ".png")); print("TEX", stem)
    elif "_rough_" in f:
        a, w, h = load_px(p); r = a[..., 0]
        m = np.stack([np.zeros_like(r), np.ones_like(r), np.ones_like(r), 1 - r], -1)
        save_px(m, w, h, os.path.join(out, stem.replace("_rough_", "_mask_") + ".png")); print("TEX", stem)
