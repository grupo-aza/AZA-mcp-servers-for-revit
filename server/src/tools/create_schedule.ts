import { z } from "zod";
import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { runRevitCommand } from "../utils/runRevitCommand.js";
import { scheduleContent, scheduleField } from "../utils/schedules.js";

export function registerCreateScheduleTool(server: McpServer) {
  server.tool(
    "create_schedule",
    "Create a schedule: of a category, of materials, or the list of sheets or views. A field that doesn't exist makes it fail with the list of those that do. Fields only used to filter or sort are added hidden. Read the result with get_schedule_data and put it on a sheet with place_views_on_sheet.",
    {
      kind: z.enum(["schedule", "materialTakeoff", "sheetList", "viewList"]).optional().describe("Default: schedule"),
      category: z.string().optional().describe("Name as shown in Revit, or built-in, such as OST_Doors. Not for lists of sheets or views"),
      areaScheme: z.string().optional().describe("Name or id. Only for OST_Areas"),
      name: z.string(),
      fields: z.array(scheduleField).min(1).max(100).describe("The columns, from left to right"),
      ...scheduleContent,
    },
    async (args) => runRevitCommand("create_schedule", args)
  );
}
