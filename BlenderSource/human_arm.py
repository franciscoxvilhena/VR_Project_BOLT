# BOLT human arms: smooth, rounder fingertips, fingernails, stylized painted texture.
# Blender 5.0: open Arms.blend, Scripting tab > Open this file > Run Script. Saves ArmSkin.png next to the .blend.
import bpy, bmesh, math
from mathutils import Vector, Matrix
from mathutils.bvhtree import BVHTree

lin = lambda *c: tuple(x ** 2.2 for x in c)  # colours below are normal sRGB picker values
SKIN, SHADOW, BLUSH, NAIL, LIGHT = lin(.93, .70, .56), lin(.62, .32, .30), lin(.90, .52, .47), lin(.97, .76, .70), lin(.98, .80, .66)
FINGERS = ['Thumb', 'Index', 'Middle', 'Ring', 'Little']

def prep(side):
    o, arm = bpy.data.objects[side + 'ArmMesh'], bpy.data.objects[side + 'Arm']
    arm.data.pose_position = 'REST'
    bm = bmesh.new(); bm.from_mesh(o.data)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=0.0005)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(o.data); bm.free()
    for f in FINGERS:  # rounder fingertips: pull the tip cap out a little before smoothing
        b = arm.data.bones[f'{side}_{f}Distal']; d = (b.tail_local - b.head_local).normalized()
        for v in o.data.vertices:
            k = max(0, 1 - (v.co - b.tail_local).length / 0.012)
            v.co += d * 0.003 * k
    sub = o.modifiers.new('Smooth', 'SUBSURF'); sub.levels = sub.render_levels = 2
    with bpy.context.temp_override(object=o, active_object=o):
        bpy.ops.object.modifier_move_to_index(modifier='Smooth', index=0)
        bpy.ops.object.modifier_apply(modifier='Smooth')
    o.data.shade_smooth()
    for v in o.data.vertices:  # chunkier stylized fingers
        if any(k in o.vertex_groups[g.group].name for g in v.groups if g.weight > 0.5 for k in ('Proximal', 'Intermediate', 'Distal')):
            v.co += v.normal * 0.0015
    return o, arm

def add_nails(o, arm, side):
    s = 1 if side == 'Right' else -1
    tree, nails = BVHTree.FromObject(o, bpy.context.evaluated_depsgraph_get(), deform=False), []
    for f in FINGERS:
        b = arm.data.bones[f'{side}_{f}Distal']; d = (b.tail_local - b.head_local).normalized()
        up = Vector((0, 0.75 * s, 0.65)) if f == 'Thumb' else Vector((0, 0, 1))
        up = (up - up.dot(d) * d).normalized(); side_dir = d.cross(up)
        p = b.head_local.lerp(b.tail_local, 0.62)
        hit = tree.ray_cast(p + up * 0.05, -up)[0]
        r = tree.find_nearest(p)[3]
        bm = bmesh.new(); bmesh.ops.create_uvsphere(bm, u_segments=12, v_segments=8, radius=1)
        bm.transform(Matrix.LocRotScale(hit - up * 0.0003, Matrix((d, side_dir, up)).transposed(), (b.length * 0.33, r * 0.8, 0.0009)))
        bm.verts.ensure_lookup_table()
        m = bpy.data.meshes.new('Nail'); bm.to_mesh(m); bm.free(); m.shade_smooth()
        n = bpy.data.objects.new('Nail', m); bpy.context.collection.objects.link(n)
        n.vertex_groups.new(name=b.name).add(range(len(m.vertices)), 1, 'REPLACE')
        m.attributes.new('nail', 'FLOAT', 'POINT').data.foreach_set('value', [1.0] * len(m.vertices))
        nails.append(n)
    o.data.attributes.new('nail', 'FLOAT', 'POINT')
    with bpy.context.temp_override(active_object=o, selected_editable_objects=[o] + nails):
        bpy.ops.object.join()

def paint_blush(o, arm, side):  # warm tint on knuckles, fingertips and elbow (hand-painted look)
    spots = [(b.head_local, 0.011) for b in arm.data.bones if any(k in b.name for k in ('Proximal', 'Intermediate', 'Distal'))]
    spots += [(arm.data.bones[f'{side}_{f}Distal'].tail_local, 0.014) for f in FINGERS] + [(arm.data.bones[f'{side}_Forearm'].head_local, 0.04)]
    a = o.data.attributes.new('blush', 'FLOAT', 'POINT')
    a.data.foreach_set('value', [min(1, sum(math.exp(-((v.co - p).length / r) ** 2) for p, r in spots)) for v in o.data.vertices])

def unwrap(o, offset):
    bpy.context.view_layer.objects.active = o
    bpy.ops.object.mode_set(mode='EDIT'); bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.smart_project(angle_limit=math.radians(60), island_margin=0.02)
    bpy.ops.object.mode_set(mode='OBJECT')
    for l in o.data.uv_layers.active.data: l.uv = (l.uv.x * 0.5 + offset, l.uv.y)

def bake(objs, path):
    img = bpy.data.images.new('ArmSkin', 2048, 2048); img.filepath_raw = path; img.file_format = 'PNG'
    mat = bpy.data.materials.new('ArmSkin'); nt = mat.node_tree; N, L = nt.nodes, nt.links; N.clear()
    def A(name):
        n = N.new('ShaderNodeAttribute'); n.attribute_name = name; return n.outputs['Fac']
    def mix(a, b, fac):
        m = N.new('ShaderNodeMix'); m.data_type = 'RGBA'; L.new(fac, m.inputs['Factor'])
        for i, c in ((6, a), (7, b)):
            L.new(c, m.inputs[i]) if not isinstance(c, tuple) else setattr(m.inputs[i], 'default_value', (*c, 1))
        return m.outputs[2]
    ao = N.new('ShaderNodeAmbientOcclusion'); ao.inputs['Distance'].default_value = 0.03; ao.samples = 32
    ramp = N.new('ShaderNodeMapRange'); ramp.inputs[1].default_value = 0.35; L.new(ao.outputs['AO'], ramp.inputs[0])
    inv = N.new('ShaderNodeMath'); inv.operation = 'SUBTRACT'; inv.inputs[0].default_value = 1; L.new(ramp.outputs[0], inv.inputs[1])
    noise = N.new('ShaderNodeTexNoise'); noise.inputs['Scale'].default_value = 60; noise.inputs['Detail'].default_value = 1
    nf = N.new('ShaderNodeMapRange'); nf.inputs[1].default_value, nf.inputs[2].default_value, nf.inputs[4].default_value = 0.4, 0.6, 0.12
    L.new(noise.outputs['Fac'], nf.inputs[0])
    c = mix(SKIN, BLUSH, A('blush'))
    c = mix(c, LIGHT, nf.outputs[0])            # soft brush-stroke variation
    c = mix(c, SHADOW, inv.outputs[0])                    # painted cavity shadows
    c = mix(c, NAIL, A('nail'))
    em = N.new('ShaderNodeEmission'); L.new(c, em.inputs[0])
    out = N.new('ShaderNodeOutputMaterial'); L.new(em.outputs[0], out.inputs[0])
    tex = N.new('ShaderNodeTexImage'); tex.image = img; N.active = tex
    for o in objs: o.data.materials.clear(); o.data.materials.append(mat)
    sc = bpy.context.scene; sc.render.engine = 'CYCLES'; sc.cycles.samples = 64; sc.render.bake.margin = 8; sc.render.bake.use_clear = False
    for o in objs:  # bake one arm at a time so the arms don't shadow each other
        for x in objs: x.hide_render = x != o
        with bpy.context.temp_override(active_object=o, selected_objects=[o], selected_editable_objects=[o]):
            bpy.ops.object.bake(type='EMIT')
    for x in objs: x.hide_render = False
    img.save()
    N.clear()  # final material: just the painted texture, matte
    bsdf, out, tex = N.new('ShaderNodeBsdfPrincipled'), N.new('ShaderNodeOutputMaterial'), N.new('ShaderNodeTexImage')
    tex.image = img; bsdf.inputs['Roughness'].default_value = 0.8
    L.new(tex.outputs[0], bsdf.inputs[0]); L.new(bsdf.outputs[0], out.inputs[0])

objs = []
for i, side in enumerate(('Left', 'Right')):
    o, arm = prep(side); add_nails(o, arm, side); paint_blush(o, arm, side); unwrap(o, i * 0.5); objs.append(o)
bake(objs, bpy.path.abspath('//ArmSkin.png'))
for side in ('Left', 'Right'): bpy.data.objects[side + 'Arm'].data.pose_position = 'POSE'
print('Done: smoothed arms, nails added, ArmSkin.png baked')
