import { z } from "zod";
import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { planPoint } from "../utils/pointMm.js";
import { runRevitCommand } from "../utils/runRevitCommand.js";

export function registerCreateAreaPlansTool(server: McpServer) {
  server.tool(
    "create_area_plans",
    "Create area plans with their boundary lines and areas, or add to an existing one. In mm. Returns the areas in m². For the table of areas, use create_schedule with category OST_Areas and the same scheme. Which walls and spaces count for each legal area depends on the city: ask the user, don't assume.",
    {
      plans: z
        .array(
          z.object({
            viewId: z.number().int().optional().describe("Area plan to add to. Without it, a new one is created"),
            scheme: z.string().optional().describe("Area scheme, by name or id. Needed for a new plan; a wrong name lists the ones there are"),
            level: z.string().optional().describe("Name or id. Needed for a new plan"),
            name: z.string().optional(),
            scale: z.number().int().min(1).max(24000).optional().describe("50 for 1:50"),
            templateId: z.number().int().optional().describe("View template, from list_views"),
            boundaries: z
              .array(z.object({ points: z.array(planPoint).min(2), closed: z.boolean().optional() }))
              .optional()
              .describe("Boundary lines. They must close around every area. For built area, follow the outside of the walls"),
            fromRooms: z
              .boolean()
              .optional()
              .describe("Draw them along the middle of the walls around the level's rooms, with one area per room, with its name and number"),
            roomIds: z.array(z.number().int()).optional().describe("With fromRooms: only these"),
            areas: z
              .array(z.object({ position: planPoint.describe("Any point inside"), name: z.string().optional(), number: z.string().optional() }))
              .optional(),
            tag: z.boolean().optional().describe("Tag the new areas. Default: true"),
          })
        )
        .min(1)
        .max(50),
    },
    async (args) => runRevitCommand("create_area_plans", args)
  );
}
