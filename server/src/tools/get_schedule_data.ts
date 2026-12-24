import { z } from "zod";
import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { runRevitCommand } from "../utils/runRevitCommand.js";

export function registerGetScheduleDataTool(server: McpServer) {
  server.tool(
    "get_schedule_data",
    "Read the rows of a Revit schedule exactly as it displays them, including units, totals and group headers. When firstRowsAreHeadings is true, the first rows hold the column headings instead of data. When hasMore is true, call again with a higher startRow before adding anything up. When upToDate is false, Revit could not refresh the schedule: tell the user the values may be old.",
    {
      scheduleId: z.number().int().optional().describe("Id of the schedule, from list_schedules"),
      scheduleName: z.string().optional().describe("Exact name of the schedule, when the id isn't known"),
      startRow: z.number().int().min(0).default(0).describe("First row to return, counted from 0"),
      maxRows: z.number().int().min(1).max(1000).default(200).describe("Most rows to return"),
    },
    async (args) => runRevitCommand("get_schedule_data", args)
  );
}
