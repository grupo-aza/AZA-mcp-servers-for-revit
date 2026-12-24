import { z } from "zod";
import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { EXPORT_HELP, exportOptions, FILE_TIMEOUT } from "../utils/files.js";
import { runRevitCommand } from "../utils/runRevitCommand.js";

export function registerExportSchedulesTool(server: McpServer) {
  server.tool(
    "export_schedules",
    `Export schedules to CSV files, one each, that Excel in Portuguese opens in columns (separated by semicolons). Values are as Revit displays them. ${EXPORT_HELP}`,
    {
      scheduleIds: z.array(z.number().int()).min(1).max(200).describe("From list_schedules"),
      ...exportOptions,
    },
    async (args) => runRevitCommand("export_schedules", args, FILE_TIMEOUT)
  );
}
