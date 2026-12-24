import { z } from "zod";
import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { runRevitCommand } from "../utils/runRevitCommand.js";

export function registerCreateLegendTool(server: McpServer) {
  server.tool(
    "create_legend",
    "Create a legend with one row per type: its drawing and a text beside it. Revit only lets programs copy legends, so the model needs at least one, and one with a legend component to draw types; if it doesn't, the error says what to ask the user. Look at the result with get_view_image, then place it with place_views_on_sheet: a legend can go on many sheets.",
    {
      name: z.string(),
      items: z
        .array(
          z.object({
            typeId: z.number().int().optional().describe("Type to draw, from get_available_family_types. Without it, the row is only text"),
            view: z
              .enum(["floorPlan", "ceilingPlan", "front", "back", "left", "right", "section"])
              .optional()
              .describe("How the type is seen. Default: floorPlan. Walls take floorPlan or section"),
            length: z.number().positive().optional().describe("Length of walls and other types drawn along a line, in mm"),
            text: z.string().optional(),
          })
        )
        .max(100)
        .describe("Rows, from top to bottom"),
      scale: z.number().int().min(1).max(24000).optional().describe("50 for 1:50"),
      spacing: z.number().positive().optional().describe("Space between rows, and between drawing and text, in mm on paper. Default: 8"),
      textTypeId: z.number().int().optional().describe("From list_annotation_types. Default: the project's"),
      sourceLegendId: z.number().int().optional().describe("Legend to copy. Default: any"),
      keepContent: z.boolean().optional().describe("Keep what the copied legend has, and add the rows below. Default: false"),
    },
    async (args) => runRevitCommand("create_legend", args)
  );
}
