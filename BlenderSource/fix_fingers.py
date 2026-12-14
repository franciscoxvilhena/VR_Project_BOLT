# Re-centre the finger bones inside Francisco's arm mesh and redo the skin weights (both arms).
# Run: Blender -b BlenderSource/Arms.blend --python fix_fingers.py
import bpy
from mathutils import Vector, Matrix
FINGERS = {'Thumb': ('Metacarpal', 'Proximal', 'Distal'), 'Index': ('Metacarpal', 'Proximal', 'Intermediate', 'Distal'),
           'Middle': ('Metacarpal', 'Proximal', 'Intermediate', 'Distal'), 'Ring': ('Metacarpal', 'Proximal', 'Intermediate', 'Distal'),
           'Little': ('Metacarpal', 'Proximal', 'Intermediate', 'Distal')}

def centre(verts, p, d, r=0.013):  # centre of the mesh slice through p, perpendicular to d
    s = [v for v in verts if abs((v - p).dot(d)) < 0.0025 and ((v - p) - (v - p).dot(d) * d).length < r]
    if len(s) < 4: return p
    c = sum(s, Vector()) / len(s)
    return c - (c - p).dot(d) * d

for side in ('Left', 'Right'):
    arm, mesh = bpy.data.objects[side + 'Arm'], bpy.data.objects[side + 'ArmMesh']
    arm.data.pose_position = 'REST'
    hidden = mesh.hide_get(); arm.hide_set(False); mesh.hide_set(False)
    bpy.context.view_layer.objects.active = arm; bpy.ops.object.mode_set(mode='EDIT')
    eb = arm.data.edit_bones
    for f, parts in FINGERS.items():
        names = [f'{side}_{f}{p}' for p in parts]
        group = [v.co.copy() for v in mesh.data.vertices
                 if any(mesh.vertex_groups[g.group].name in names[1:] and g.weight > .3 for g in v.groups)]
        for i, n in enumerate(names[1:], 1):  # move each joint (head of the next bone) to the finger's centre
            b = eb[n]; d = (b.tail - b.head).normalized()
            b.head = centre(group, b.head, d)
            eb[names[i - 1]].tail = b.head
        tip = eb[names[-1]]; d = (tip.tail - tip.head).normalized()
        tip.tail = centre(group, tip.head.lerp(tip.tail, .85), d) + d * (tip.tail - tip.head).length * .15
    bpy.ops.object.mode_set(mode='OBJECT')
    # fresh, smooth automatic weights so the knuckles bend round instead of pinching
    mesh.vertex_groups.clear()
    mesh.modifiers.clear(); mesh.parent = None
    for o in bpy.context.selected_objects: o.select_set(False)
    mesh.select_set(True); arm.select_set(True)
    bpy.context.view_layer.objects.active = arm
    up, down = Matrix.Scale(10, 4), Matrix.Scale(.1, 4)  # bone heat weighting fails on very small meshes, so work 10x bigger
    mesh.data.transform(up); arm.data.transform(up)
    bpy.ops.object.parent_set(type='ARMATURE_AUTO')
    mesh.data.transform(down); arm.data.transform(down)
    for vg in [g for g in mesh.vertex_groups if 'Cuff' in g.name]: mesh.vertex_groups.remove(vg)
    phal = {vg.index for vg in mesh.vertex_groups if any(k in vg.name for k in ('Proximal', 'Intermediate', 'Distal'))}
    for v in mesh.data.vertices:  # thicker fingers, fading out towards the palm
        v.co += v.normal * 0.0013 * min(1, sum(g.weight for g in v.groups if g.group in phal))
    arm.data.pose_position = 'POSE'; mesh.hide_set(hidden)
print('Done: finger bones centred, weights rebuilt')
