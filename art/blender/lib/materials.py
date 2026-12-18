"""The three materials a Lane Wars model may use.

  Palette    albedo = vertex colour (COLOR_0).  Everything that is not team
             coloured or glowing.
  TeamColor  albedo = team colour x vertex colour.  The vertex colour on these
             faces is a grey shading value (baked AO), so the client's
             replacement material keeps the shading if it multiplies by the
             vertex colour (StandardMaterial3D.vertex_color_use_as_albedo).
  Glow       emissive (glowing sap, spirit eyes).  One glow colour per model.
"""
import bpy

from . import palette as pal
from .geom import PALETTE, TEAM, GLOW

ATTR = 'Col'
ROUGHNESS = 0.85
GLOW_STRENGTH = 1.0


def _new(name):
    old = bpy.data.materials.get(name)
    if old is not None:
        bpy.data.materials.remove(old)
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    m.use_backface_culling = True
    nt = m.node_tree
    for n in list(nt.nodes):
        nt.nodes.remove(n)
    out = nt.nodes.new('ShaderNodeOutputMaterial')
    bsdf = nt.nodes.new('ShaderNodeBsdfPrincipled')
    bsdf.inputs['Roughness'].default_value = ROUGHNESS
    bsdf.inputs['Metallic'].default_value = 0.0
    nt.links.new(bsdf.outputs['BSDF'], out.inputs['Surface'])
    vc = nt.nodes.new('ShaderNodeVertexColor')
    vc.layer_name = ATTR
    return m, nt, bsdf, vc


def palette_material():
    m, nt, bsdf, vc = _new(PALETTE)
    nt.links.new(vc.outputs['Color'], bsdf.inputs['Base Color'])
    return m


def team_material(color=None, name=TEAM):
    color = color or pal.TEAM_BLUE
    m, nt, bsdf, vc = _new(name)
    mixn = nt.nodes.new('ShaderNodeMix')
    mixn.data_type = 'RGBA'
    mixn.blend_type = 'MULTIPLY'
    mixn.inputs[0].default_value = 1.0
    nt.links.new(vc.outputs['Color'], mixn.inputs[6])
    mixn.inputs[7].default_value = (color[0], color[1], color[2], 1.0)
    nt.links.new(mixn.outputs[2], bsdf.inputs['Base Color'])
    m.diffuse_color = (color[0], color[1], color[2], 1.0)
    return m


def glow_material(color=None):
    color = color or pal.GLOW_SAP
    m, nt, bsdf, vc = _new(GLOW)
    nt.links.new(vc.outputs['Color'], bsdf.inputs['Base Color'])
    bsdf.inputs['Emission Color'].default_value = (color[0], color[1], color[2], 1.0)
    bsdf.inputs['Emission Strength'].default_value = GLOW_STRENGTH
    return m


def ground_material(color=None, name='PreviewGround'):
    color = color or pal.GROUND
    old = bpy.data.materials.get(name)
    if old is not None:
        return old
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    bsdf = m.node_tree.nodes.get('Principled BSDF')
    bsdf.inputs['Base Color'].default_value = (color[0], color[1], color[2], 1.0)
    bsdf.inputs['Roughness'].default_value = 1.0
    return m


def flat_material(name, color, emission=0.0):
    old = bpy.data.materials.get(name)
    if old is not None:
        return old
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    bsdf = m.node_tree.nodes.get('Principled BSDF')
    bsdf.inputs['Base Color'].default_value = (color[0], color[1], color[2], 1.0)
    bsdf.inputs['Roughness'].default_value = 1.0
    if emission > 0:
        bsdf.inputs['Emission Color'].default_value = (color[0], color[1], color[2], 1.0)
        bsdf.inputs['Emission Strength'].default_value = emission
    return m
