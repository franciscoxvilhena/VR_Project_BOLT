# BOLT prosthetic right arm: human upper arm + metal forearm, split wrist cuff and mechanical hand.
# Blender 5.0: run AFTER human_arm.py, on the same Arms.blend (Scripting tab > Open > Run Script).
# Adds RightProstheticMesh (skinned to RightArm) and two cuff bones: Right_CuffTop / Right_CuffBottom.
import bpy, bmesh, math
from mathutils import Vector, Matrix

arm, human = bpy.data.objects['RightArm'], bpy.data.objects['RightArmMesh']
B = arm.data.bones
lin = lambda *c: tuple(x ** 2.2 for x in c)

def material(name, color, metal, rough):
    m = bpy.data.materials.get(name) or bpy.data.materials.new(name)
    p = m.node_tree.nodes['Principled BSDF']
    p.inputs['Base Color'].default_value = (*lin(*color), 1)
    p.inputs['Metallic'].default_value, p.inputs['Roughness'].default_value = metal, rough
    return m

SKIN = human.data.materials[0]
STEEL, BRASS, DARK = material('Steel', (.72, .75, .80), .7, .35), material('Brass', (.80, .64, .38), .8, .3), material('Gunmetal', (.24, .26, .30), .6, .45)
MATS = [SKIN, STEEL, BRASS, DARK]

def frame(d, up=Vector((0, 0, 1))):  # rotation whose X = along d, Z = dorsal (back of hand)
    up = (up - up.dot(d) * d).normalized()
    return Matrix((d, up.cross(d), up)).transposed()

parts = []  # (bmesh, bone name, material)
def add(bm, bone, mat): parts.append((bm, bone, MATS.index(mat)))

def box(center, rot, size, bevel=0.35):
    bm = bmesh.new(); bmesh.ops.create_cube(bm, size=1)
    bmesh.ops.bevel(bm, geom=bm.edges[:], offset=bevel, segments=3, affect='EDGES', profile=0.5)
    bm.transform(Matrix.LocRotScale(center, rot, size)); return bm

def tube(p0, p1, r0, r1, rot, sides=24, flat=0.8, half=0):  # elliptical tube; half=+1/-1 keeps the top/bottom half only
    bm = bmesh.new(); L = (p1 - p0).length
    a0, a1 = (0, math.pi) if half > 0 else (math.pi, 2 * math.pi) if half < 0 else (0, 2 * math.pi)
    n = sides // 2 + 1 if half else sides
    ring = lambda x, r: [bm.verts.new((x, r * math.cos(a0 + (a1 - a0) * i / (n - (1 if half else 0))), r * flat * math.sin(a0 + (a1 - a0) * i / (n - (1 if half else 0))))) for i in range(n)]
    rings = [ring(0, r0 * .93), ring(L * .08, r0), ring(L * .92, r1), ring(L, r1 * .93)]
    for ra, rb in zip(rings, rings[1:]):
        for i in range(n - (1 if half else 0)):
            bm.faces.new((ra[i], ra[(i + 1) % n], rb[(i + 1) % n], rb[i]))
    for ra, rb in zip(rings, rings[1:]) if half else ():  # flat cut face of a half ring
        bm.faces.new((ra[-1], rb[-1], rb[0], ra[0]))
    bmesh.ops.contextual_create(bm, geom=rings[0]); bmesh.ops.contextual_create(bm, geom=rings[-1])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.transform(Matrix.Translation((0, 0, half * .0008)))  # thin seam between the halves
    bm.transform(Matrix.LocRotScale(p0, rot, (1, 1, 1))); return bm

# --- forearm ---------------------------------------------------------------
fa = B['Right_Forearm']; e, w = fa.head_local, fa.tail_local; d = (w - e).normalized(); R = frame(d)
c = Vector((0, 0.005, -0.003)); at = lambda t: e.lerp(w, t) + c
add(tube(at(-.02), at(.2), .043, .038, R), 'Right_Forearm', DARK)               # elbow socket
add(tube(at(.20), at(.90), .034, .026, R), 'Right_Forearm', STEEL)              # forearm shell
add(tube(at(.53), at(.55), .0335, .032, R), 'Right_Forearm', DARK)             # panel groove
add(box(at(.6) + R @ Vector((0, 0, .0215)), R, (.12, .032, .008), .3), 'Right_Forearm', DARK)  # top plate (tool buttons sit here)
add(tube(at(.90), at(.97), .022, .021, R), 'Right_Forearm', DARK)               # wrist socket the hand slides into
# split cuff: each half on its own bone so it can slide outwards
for s, name in ((1, 'Right_CuffTop'), (-1, 'Right_CuffBottom')):
    add(tube(at(.88), at(1.0), .036, .036, R, flat=.85, half=s), name, BRASS)
    add(tube(at(.925), at(.955), .0375, .0375, R, flat=.85, half=s), name, DARK)

# --- hand --------------------------------------------------------------------
def seg(bone, w, h, up=Vector((0, 0, 1)), mat=STEEL, joint=True):
    b = B[bone]; d = (b.tail_local - b.head_local); rot = frame(d.normalized(), up)
    add(box(b.head_local.lerp(b.tail_local, .55), rot, (d.length * .8, w, h), .25), bone, mat)
    if joint:  # knuckle pin across the joint
        j = bmesh.new(); bmesh.ops.create_cone(j, cap_ends=True, segments=12, radius1=h * .36, radius2=h * .36, depth=w * 1.02)
        j.transform(Matrix.LocRotScale(b.head_local, rot @ Matrix.Rotation(math.pi / 2, 3, 'X'), (1, 1, 1))); add(j, bone, BRASS)

mc = B['Right_MiddleMetacarpal']; d = (mc.tail_local - mc.head_local).normalized(); P = frame(d)
add(box(mc.head_local.lerp(mc.tail_local, .55) + Vector((0, -.003, -.004)), P, (.085, .072, .026), .3), 'Right_MiddleMetacarpal', STEEL)  # palm
add(box(mc.head_local.lerp(mc.tail_local, .55) + P @ Vector((0, 0, .011)), P, (.06, .058, .01), .4), 'Right_MiddleMetacarpal', DARK)   # back plate
thumb_up = Vector((0, .75, .65))
seg('Right_ThumbMetacarpal', .024, .02, thumb_up, joint=False)
for f, wd in (('Index', .017), ('Middle', .018), ('Ring', .017), ('Little', .015)):
    for k, part in enumerate(('Proximal', 'Intermediate', 'Distal')):
        seg(f'Right_{f}{part}', wd * (1 - k * .08), wd * .9 * (1 - k * .08))
for k, part in enumerate(('Proximal', 'Distal')):
    seg(f'Right_Thumb{part}', .019 - k * .002, .017 - k * .002, thumb_up)

# --- human upper arm (skin) kept above the socket -------------------------------
upper = human.data.copy(); bm = bmesh.new(); bm.from_mesh(upper)
bmesh.ops.delete(bm, geom=[f for f in bm.faces if any((v.co - e).dot(d) > .012 for v in f.verts)], context='FACES')
bm.to_mesh(upper); bm.free()

# --- cuff bones ----------------------------------------------------------------
bpy.context.view_layer.objects.active = arm; bpy.ops.object.mode_set(mode='EDIT')
for s, name in ((1, 'Right_CuffTop'), (-1, 'Right_CuffBottom')):
    eb = arm.data.edit_bones.get(name) or arm.data.edit_bones.new(name)
    eb.head = at(.94) + R @ Vector((0, 0, .025 * s)); eb.tail = eb.head + R @ Vector((0, 0, .02 * s))
    eb.parent = arm.data.edit_bones['Right_Forearm']
bpy.ops.object.mode_set(mode='OBJECT')

# --- build the skinned mesh ------------------------------------------------------
old = bpy.data.objects.get('RightProstheticMesh')
if old: bpy.data.objects.remove(old)
o = bpy.data.objects.new('RightProstheticMesh', upper); bpy.context.collection.objects.link(o)
o.parent = arm; o.modifiers.new('Armature', 'ARMATURE').object = arm
for vg in human.vertex_groups: o.vertex_groups.new(name=vg.name)
for s in ('Right_CuffTop', 'Right_CuffBottom'): o.vertex_groups.new(name=s)
o.data.materials.clear(); [o.data.materials.append(m) for m in MATS]
for bm, bone, mi in parts:
    m = bpy.data.meshes.new('part'); bm.to_mesh(m); bm.free()
    for p in m.polygons: p.material_index = mi
    m.shade_smooth(); po = bpy.data.objects.new('part', m); bpy.context.collection.objects.link(po)
    po.vertex_groups.new(name=bone).add(range(len(m.vertices)), 1, 'REPLACE')
    for mm in MATS: m.materials.append(mm)
    with bpy.context.temp_override(active_object=o, selected_editable_objects=[o, po]): bpy.ops.object.join()
o.data.set_sharp_from_angle(angle=math.radians(40))  # keep hard metal edges, smooth curves
human.hide_set(True)
bpy.ops.export_scene.fbx(filepath=bpy.path.abspath('//Arms.fbx'), object_types={'ARMATURE', 'MESH'}, bake_anim=False, path_mode='COPY', embed_textures=True)
print('Done: RightProstheticMesh built, Arms.fbx exported next to the .blend')
