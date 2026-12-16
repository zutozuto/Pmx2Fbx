bl_info = {
    "name": "Pmx2Fbx - Unity Return",
    "author": "Pmx2Fbx",
    "version": (2, 0, 0),
    "blender": (3, 6, 0),
    "location": "File > Export > Pmx2Fbx - Unity",
    "description": "Export a selected metre-scale avatar to Unity without local scale compensation",
    "category": "Import-Export",
}

import bpy
from bpy_extras.io_utils import ExportHelper
from bpy.props import StringProperty


class PMX2FBX_OT_unity_return(bpy.types.Operator, ExportHelper):
    bl_idname = "export_scene.pmx2fbx_unity"
    bl_label = "Pmx2Fbx - Unity (.fbx)"
    filename_ext = ".fbx"
    filter_glob: StringProperty(default="*.fbx", options={"HIDDEN"})

    def execute(self, context):
        if context.mode != "OBJECT":
            self.report({"ERROR"}, "Switch to Object Mode before exporting.")
            return {"CANCELLED"}
        items = [o for o in context.selected_objects if o.type in {"ARMATURE", "MESH"}]
        arms = [o for o in items if o.type == "ARMATURE"]
        meshes = [o for o in items if o.type == "MESH"]
        if len(arms) != 1 or not meshes:
            self.report({"ERROR"}, "Select one armature and the meshes to export.")
            return {"CANCELLED"}
        if any(m.find_armature() != arms[0] for m in meshes):
            self.report({"ERROR"}, "Select only meshes bound to the selected armature.")
            return {"CANCELLED"}
        units = context.scene.unit_settings
        if units.system != "NONE" and abs(units.scale_length - 1.0) > 1e-5:
            self.report({"ERROR"}, "Use a metre-scale scene with Unit Scale 1.")
            return {"CANCELLED"}
        for obj in items:
            if any(abs(s - 1) > 1e-4 for scale in (obj.scale, obj.matrix_world.to_scale()) for s in scale):
                self.report({"ERROR"}, obj.name + " has non-unit scale. Check the original import and parents.")
                return {"CANCELLED"}
        return bpy.ops.export_scene.fbx(
            filepath=self.filepath, use_selection=True, object_types={"ARMATURE", "MESH"},
            global_scale=1.0, apply_unit_scale=True, apply_scale_options="FBX_SCALE_UNITS",
            axis_forward="-Z", axis_up="Y", use_space_transform=True, bake_space_transform=False,
            add_leaf_bones=False, use_armature_deform_only=False, use_mesh_modifiers=False,
            bake_anim=False, path_mode="AUTO",
        )


def draw_menu(self, context):
    self.layout.operator(PMX2FBX_OT_unity_return.bl_idname, text=PMX2FBX_OT_unity_return.bl_label)


def register():
    bpy.utils.register_class(PMX2FBX_OT_unity_return)
    bpy.types.TOPBAR_MT_file_export.append(draw_menu)


def unregister():
    bpy.types.TOPBAR_MT_file_export.remove(draw_menu)
    bpy.utils.unregister_class(PMX2FBX_OT_unity_return)


if __name__ == "__main__":
    register()
