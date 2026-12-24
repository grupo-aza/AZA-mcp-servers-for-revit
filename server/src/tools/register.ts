import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { addDryRunOption } from "../utils/dryRun.js";
import { registerAIElementFilterTool } from "./ai_element_filter.js";
import { registerAlignViewsOnSheetsTool } from "./align_views_on_sheets.js";
import { registerAnalyzeModelStatisticsTool } from "./analyze_model_statistics.js";
import { registerAnswerRevitDialogTool } from "./answer_revit_dialog.js";
import { registerChangeElementTypeTool } from "./change_element_type.js";
import { registerCheckPipeNetworkTool } from "./check_pipe_network.js";
import { registerCheckStairsTool } from "./check_stairs.js";
import { registerChooseRevitTool } from "./choose_revit.js";
import { registerColorElementsTool } from "./color_elements.js";
import { registerConnectPipesAndConduitsTool } from "./connect_pipes_and_conduits.js";
import { registerCreateAreaPlansTool } from "./create_area_plans.js";
import { registerCreateDetailLinesTool } from "./create_detail_lines.js";
import { registerCreateDimensionsTool } from "./create_dimensions.js";
import { registerCreateFamilyTool } from "./create_family.js";
import { registerCreateFilledRegionsTool } from "./create_filled_regions.js";
import { registerCreateGridTool } from "./create_grid.js";
import { registerCreateLegendTool } from "./create_legend.js";
import { registerCreateLevelTool } from "./create_level.js";
import { registerCreateLineBasedElementTool } from "./create_line_based_element.js";
import { registerCreateOpeningsTool } from "./create_openings.js";
import { registerCreatePipesAndConduitsTool } from "./create_pipes_and_conduits.js";
import { registerCreatePointBasedElementTool } from "./create_point_based_element.js";
import { registerCreateRailingsTool } from "./create_railings.js";
import { registerCreateRoomTool } from "./create_room.js";
import { registerCreateRoomFloorsTool } from "./create_room_floors.js";
import { registerCreateRoomSeparatorsTool } from "./create_room_separators.js";
import { registerCreateScheduleTool } from "./create_schedule.js";
import { registerCreateSheetsTool } from "./create_sheets.js";
import { registerCreateStairsTool } from "./create_stairs.js";
import { registerCreateStructuralFramingSystemTool } from "./create_structural_framing_system.js";
import { registerCreateSurfaceBasedElementTool } from "./create_surface_based_element.js";
import { registerCreateTextNotesTool } from "./create_text_notes.js";
import { registerCreateViewsTool } from "./create_views.js";
import { registerDeleteElementTool } from "./delete_element.js";
import { registerDimensionGridsTool } from "./dimension_grids.js";
import { registerDimensionRoomsTool } from "./dimension_rooms.js";
import { registerEditFamilyTool } from "./edit_family.js";
import { registerEditScheduleTool } from "./edit_schedule.js";
import { registerExportDwgTool } from "./export_dwg.js";
import { registerExportIfcTool } from "./export_ifc.js";
import { registerExportPdfTool } from "./export_pdf.js";
import { registerExportRoomDataTool } from "./export_room_data.js";
import { registerExportSchedulesTool } from "./export_schedules.js";
import { registerFindOverlappingAnnotationsTool } from "./find_overlapping_annotations.js";
import { registerGetApiHelpTool } from "./get_api_help.js";
import { registerGetAvailableFamilyTypesTool } from "./get_available_family_types.js";
import { registerGetConnectorsTool } from "./get_connectors.js";
import { registerGetCurrentViewElementsTool } from "./get_current_view_elements.js";
import { registerGetCurrentViewInfoTool } from "./get_current_view_info.js";
import { registerGetFamilyDefinitionTool } from "./get_family_definition.js";
import { registerGetMaterialQuantitiesTool } from "./get_material_quantities.js";
import { registerGetRevitStatusTool } from "./get_revit_status.js";
import { registerGetScheduleDataTool } from "./get_schedule_data.js";
import { registerGetSelectedElementsTool } from "./get_selected_elements.js";
import { registerGetTypeLayersTool } from "./get_type_layers.js";
import { registerGetViewImageTool } from "./get_view_image.js";
import { registerInsertOnPipesTool } from "./insert_on_pipes.js";
import { registerJoinElementsTool } from "./join_elements.js";
import { registerLinkFilesTool } from "./link_files.js";
import { registerListAnnotationTypesTool } from "./list_annotation_types.js";
import { registerListFamilyTemplatesTool } from "./list_family_templates.js";
import { registerListSchedulesTool } from "./list_schedules.js";
import { registerListViewsTool } from "./list_views.js";
import { registerLoadFamiliesTool } from "./load_families.js";
import { registerNumberStacksTool } from "./number_stacks.js";
import { registerOperateElementTool } from "./operate_element.js";
import { registerPlaceViewsOnSheetTool } from "./place_views_on_sheet.js";
import { registerQueryStoredDataTool } from "./query_stored_data.js";
import { registerSaveModelTool } from "./save_model.js";
import { registerSaveModelCopyTool } from "./save_model_copy.js";
import { registerSayHelloTool } from "./say_hello.js";
import { registerSendCodeToRevitTool } from "./send_code_to_revit.js";
import { registerSetElementParametersTool } from "./set_element_parameters.js";
import { registerSetPipeSlopeTool } from "./set_pipe_slope.js";
import { registerSetSheetCollectionsTool } from "./set_sheet_collections.js";
import { registerSetTypeLayersTool } from "./set_type_layers.js";
import { registerSetViewFiltersTool } from "./set_view_filters.js";
import { registerSetViewPropertiesTool } from "./set_view_properties.js";
import { registerSetViewTemplatesTool } from "./set_view_templates.js";
import { registerStoreProjectDataTool } from "./store_project_data.js";
import { registerStoreRoomDataTool } from "./store_room_data.js";
import { registerTagAllRoomsTool } from "./tag_all_rooms.js";
import { registerTagAllWallsTool } from "./tag_all_walls.js";
import { registerTagElementsTool } from "./tag_elements.js";
import { registerTransformElementsTool } from "./transform_elements.js";
import { registerUndoLastChangeTool } from "./undo_last_change.js";

// Listed by hand because a standalone executable has no tools folder to scan at runtime.
// test/register.test.ts fails if a tool file is missing here.
export const toolRegistrations: ((server: McpServer) => void)[] = [
  registerAIElementFilterTool,
  registerAlignViewsOnSheetsTool,
  registerAnalyzeModelStatisticsTool,
  registerAnswerRevitDialogTool,
  registerChangeElementTypeTool,
  registerCheckPipeNetworkTool,
  registerCheckStairsTool,
  registerChooseRevitTool,
  registerColorElementsTool,
  registerConnectPipesAndConduitsTool,
  registerCreateAreaPlansTool,
  registerCreateDetailLinesTool,
  registerCreateDimensionsTool,
  registerCreateFamilyTool,
  registerCreateFilledRegionsTool,
  registerCreateGridTool,
  registerCreateLegendTool,
  registerCreateLevelTool,
  registerCreateLineBasedElementTool,
  registerCreateOpeningsTool,
  registerCreatePipesAndConduitsTool,
  registerCreatePointBasedElementTool,
  registerCreateRailingsTool,
  registerCreateRoomFloorsTool,
  registerCreateRoomSeparatorsTool,
  registerCreateRoomTool,
  registerCreateScheduleTool,
  registerCreateSheetsTool,
  registerCreateStairsTool,
  registerCreateStructuralFramingSystemTool,
  registerCreateSurfaceBasedElementTool,
  registerCreateTextNotesTool,
  registerCreateViewsTool,
  registerDeleteElementTool,
  registerDimensionGridsTool,
  registerDimensionRoomsTool,
  registerEditFamilyTool,
  registerEditScheduleTool,
  registerExportDwgTool,
  registerExportIfcTool,
  registerExportPdfTool,
  registerExportRoomDataTool,
  registerExportSchedulesTool,
  registerFindOverlappingAnnotationsTool,
  registerGetApiHelpTool,
  registerGetAvailableFamilyTypesTool,
  registerGetConnectorsTool,
  registerGetCurrentViewElementsTool,
  registerGetCurrentViewInfoTool,
  registerGetFamilyDefinitionTool,
  registerGetMaterialQuantitiesTool,
  registerGetRevitStatusTool,
  registerGetScheduleDataTool,
  registerGetSelectedElementsTool,
  registerGetTypeLayersTool,
  registerGetViewImageTool,
  registerInsertOnPipesTool,
  registerJoinElementsTool,
  registerLinkFilesTool,
  registerListAnnotationTypesTool,
  registerListFamilyTemplatesTool,
  registerListSchedulesTool,
  registerListViewsTool,
  registerLoadFamiliesTool,
  registerNumberStacksTool,
  registerOperateElementTool,
  registerPlaceViewsOnSheetTool,
  registerQueryStoredDataTool,
  registerSaveModelCopyTool,
  registerSaveModelTool,
  registerSayHelloTool,
  registerSendCodeToRevitTool,
  registerSetElementParametersTool,
  registerSetPipeSlopeTool,
  registerSetSheetCollectionsTool,
  registerSetTypeLayersTool,
  registerSetViewFiltersTool,
  registerSetViewPropertiesTool,
  registerSetViewTemplatesTool,
  registerStoreProjectDataTool,
  registerStoreRoomDataTool,
  registerTagAllRoomsTool,
  registerTagAllWallsTool,
  registerTagElementsTool,
  registerTransformElementsTool,
  registerUndoLastChangeTool,
];

/** Tools whose changes to the model can be rehearsed first. Their commands override GetModelAccess in the plugin. */
export const rehearsableTools = new Set<(server: McpServer) => void>([
  registerAlignViewsOnSheetsTool,
  registerChangeElementTypeTool,
  registerColorElementsTool,
  registerConnectPipesAndConduitsTool,
  registerCreateAreaPlansTool,
  registerCreateDetailLinesTool,
  registerCreateDimensionsTool,
  registerCreateFilledRegionsTool,
  registerCreateGridTool,
  registerCreateLegendTool,
  registerCreateLevelTool,
  registerCreateLineBasedElementTool,
  registerCreateOpeningsTool,
  registerCreatePipesAndConduitsTool,
  registerCreatePointBasedElementTool,
  registerCreateRailingsTool,
  registerCreateRoomFloorsTool,
  registerCreateRoomSeparatorsTool,
  registerCreateRoomTool,
  registerCreateScheduleTool,
  registerCreateSheetsTool,
  registerCreateStairsTool,
  registerCreateStructuralFramingSystemTool,
  registerCreateSurfaceBasedElementTool,
  registerCreateTextNotesTool,
  registerCreateViewsTool,
  registerDeleteElementTool,
  registerDimensionGridsTool,
  registerDimensionRoomsTool,
  registerEditScheduleTool,
  registerInsertOnPipesTool,
  registerJoinElementsTool,
  registerLinkFilesTool,
  registerLoadFamiliesTool,
  registerNumberStacksTool,
  registerOperateElementTool,
  registerPlaceViewsOnSheetTool,
  registerSendCodeToRevitTool,
  registerSetElementParametersTool,
  registerSetPipeSlopeTool,
  registerSetSheetCollectionsTool,
  registerSetTypeLayersTool,
  registerSetViewFiltersTool,
  registerSetViewPropertiesTool,
  registerSetViewTemplatesTool,
  registerTagAllRoomsTool,
  registerTagAllWallsTool,
  registerTagElementsTool,
  registerTransformElementsTool,
]);

export function registerTools(server: McpServer) {
  const withDryRun = addDryRunOption(server);
  for (const register of toolRegistrations) {
    register(rehearsableTools.has(register) ? withDryRun : server);
  }
}
