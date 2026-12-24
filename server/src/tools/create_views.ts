import { z } from "zod";
import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { planPoint } from "../utils/pointMm.js";
import { runRevitCommand } from "../utils/runRevitCommand.js";

export function registerCreateViewsTool(server: McpServer) {
  server.tool(
    "create_views",
    "Create plans, sections, elevations, 3D views and drafting views, or duplicate a view. All in mm, in the project's coordinates. If one view can't be created, none is. Look at the result with get_view_image.",
    {
      views: z
        .array(
          z.object({
            type: z
              .enum(["floorPlan", "ceilingPlan", "structuralPlan", "section", "elevation", "3d", "drafting", "duplicate"])
              .describe(
                "Plans need level. section needs from, to, bottom and top. elevation needs from and looksTo. duplicate needs sourceViewId"
              ),
            name: z.string().optional().describe("Must not be used by another view of the same type. Revit picks one if omitted"),
            level: z.string().optional().describe("Name or id of the level of a plan"),
            from: planPoint
              .optional()
              .describe("Section: left end of the cut line, as seen in the section. Elevation: where the mark goes"),
            to: planPoint
              .optional()
              .describe("Section: right end of the cut line. A line drawn from left to right on the plan looks up the plan (north)"),
            bottom: z.number().optional().describe("Section: elevation of its lower edge"),
            top: z.number().optional().describe("Section: elevation of its upper edge"),
            depth: z.number().positive().optional().describe("How far a section (default 3000) or elevation sees"),
            looksTo: z.enum(["north", "south", "east", "west"]).optional().describe("Elevation: which way it looks, by project north"),
            aroundElementIds: z.array(z.number().int()).optional().describe("3d: cut the view around these elements"),
            sourceViewId: z.number().int().optional().describe("duplicate: the view to copy"),
            duplicateMode: z
              .enum(["duplicate", "withDetailing", "asDependent"])
              .optional()
              .describe("duplicate: without annotations (default), with them, or as a dependent view"),
            scale: z.number().int().min(1).max(24000).optional().describe("50 for 1:50"),
            viewTypeId: z.number().int().optional().describe("From list_views with include viewTypes. Default: the project's"),
            templateId: z.number().int().optional().describe("View template, from list_views with include templates"),
          })
        )
        .min(1)
        .max(50),
    },
    async (args) => runRevitCommand("create_views", args)
  );
}
