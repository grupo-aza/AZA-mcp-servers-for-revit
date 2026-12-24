import { z } from "zod";
import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { runRevitCommand } from "../utils/runRevitCommand.js";

export function registerListSchedulesTool(server: McpServer) {
  server.tool(
    "list_schedules",
    "List the schedules in the Revit model (tabelas/quantitativos) with their id, name, category and column headings. Read one with get_schedule_data.",
    {
      nameContains: z.string().optional().describe("List only schedules whose name contains this text"),
    },
    async (args) => runRevitCommand("list_schedules", args)
  );
}
