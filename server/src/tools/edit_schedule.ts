import { z } from "zod";
import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { runRevitCommand } from "../utils/runRevitCommand.js";
import { scheduleContent, scheduleField } from "../utils/schedules.js";

export function registerEditScheduleTool(server: McpServer) {
  server.tool(
    "edit_schedule",
    "Change a schedule's columns, filters, sorting, grouping, totals or name. What isn't given stays as it is. It changes the table, not the elements in it: for their values, use set_element_parameters.",
    {
      scheduleId: z.number().int().describe("From list_schedules"),
      name: z.string().optional(),
      fields: z.array(scheduleField).max(100).optional().describe("Columns to change, or to add at the end if the schedule doesn't have them"),
      removeFields: z.array(z.string()).optional().describe("Also removes the filters and sorting that use them"),
      fieldOrder: z.array(z.string()).optional().describe("Columns to put first, in this order; the others follow"),
      ...scheduleContent,
    },
    async (args) => runRevitCommand("edit_schedule", args)
  );
}
