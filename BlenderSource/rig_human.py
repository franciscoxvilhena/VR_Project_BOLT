# Put Francisco's textured HumanArm.fbx (a left arm) onto both armatures in Arms.blend, replacing the human arm meshes
# and the skin part of the prosthetic. Weights are copied from the old meshes, which have the same shape.
# Run: Blender -b BlenderSource/Arms.blend --python BlenderSource/rig_human.py -- /path/to/HumanArm.fbx
import bpy, bmesh, sys
from mathutils import Vector, Matrix

bpy.ops.import_scene.fbx(filepath=sys.argv[-1])
new = bpy.context.selected_objects[0]
new.data.transform(new.matrix_world); new.matrix_world = Matrix()
for n in ('LeftArm', 'RightArm'): bpy.data.objects[n].data.pose_position = 'REST'

def bounds(o): return [Vector([f(v.co[i] for v in o.data.vertices) for i in range(3)]) for f in (min, max)]
def centre(o, x): p = [v.co for v in o.data.vertices if abs(v.co.x - x) < .01]; return sum(p, Vector()) / len(p)

old = bpy.data.objects['LeftArmMesh']                   # fit: same length, shoulder at x=0, forearm centred on the old one
(mn, mx), (omn, omx) = bounds(new), bounds(old)
new.data.transform(Matrix.Scale((omx.x - omn.x) / (mx.x - mn.x), 4) @ Matrix.Translation(-mn))
off = centre(old, .38) - centre(new, .38); off.x = 0; new.data.transform(Matrix.Translation(off))

def rigged(side):  # copy of the new arm (mirrored for the right) with weights from the old mesh of that side
    o = new.copy(); o.data = new.data.copy(); bpy.context.collection.objects.link(o)
    if side == 'Right':
        o.data.transform(Matrix.Scale(-1, 4, (0, 1, 0))); o.data.flip_normals()
    src = bpy.data.objects[side + 'ArmMesh']
    for vg in src.vertex_groups: o.vertex_groups.new(name=vg.name)
    dt = o.modifiers.new('w', 'DATA_TRANSFER'); dt.object = src; dt.use_vert_data = True
    dt.data_types_verts = {'VGROUP_WEIGHTS'}; dt.vert_mapping = 'POLYINTERP_NEAREST'
    bpy.context.view_layer.objects.active = o
    bpy.ops.object.modifier_apply(modifier='w')
    return o

for side in ('Left', 'Right'):
    o, target = rigged(side), bpy.data.objects[side + 'ArmMesh']
    target.vertex_groups.clear()
    for vg in o.vertex_groups: target.vertex_groups.new(name=vg.name)
    target.data = o.data; bpy.data.objects.remove(o)

# prosthetic: swap its skin (material slot 0) for the new right upper arm
p, right = bpy.data.objects['RightProstheticMesh'], bpy.data.objects['RightArmMesh']
fa = bpy.data.objects['RightArm'].data.bones['Right_Forearm']; d = (fa.tail_local - fa.head_local).normalized()
bm = bmesh.new(); bm.from_mesh(p.data)
bmesh.ops.delete(bm, geom=[f for f in bm.faces if f.material_index == 0], context='FACES'); bm.to_mesh(p.data); bm.free()
p.data.materials[0] = right.data.materials[0]
skin = right.copy(); skin.data = right.data.copy(); bpy.context.collection.objects.link(skin)
bm = bmesh.new(); bm.from_mesh(skin.data)
bmesh.ops.delete(bm, geom=[f for f in bm.faces if any((v.co - fa.head_local).dot(d) > .012 for v in f.verts)], context='FACES')
bm.to_mesh(skin.data); bm.free()
with bpy.context.temp_override(active_object=p, selected_editable_objects=[p, skin]): bpy.ops.object.join()

bpy.data.objects.remove(new)
for n in ('LeftArm', 'RightArm'): bpy.data.objects[n].data.pose_position = 'POSE'
bpy.ops.wm.save_mainfile(compress=True)
bpy.ops.export_scene.fbx(filepath=bpy.path.abspath('//Arms.fbx'), object_types={'ARMATURE', 'MESH'}, bake_anim=False, path_mode='COPY', embed_textures=True)
print('Done: new human arm rigged, Arms.fbx exported')
