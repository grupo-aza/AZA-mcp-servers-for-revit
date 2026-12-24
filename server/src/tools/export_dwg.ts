import { z } from "zod";
import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { EXPORT_HELP, exportOptions, FILE_TIMEOUT } from "../utils/files.js";
import { runRevitCommand } from "../utils/runRevitCommand.js";

export function registerExportDwgTool(server: McpServer) {
  server.tool(
    "export_dwg",
    `Export sheets and views to DWG, one file each, with the layers and colors of the project's export setup. ${EXPORT_HELP}`,
    {
      viewIds: z.array(z.number().int()).min(1).max(300).describe("Sheets or views, from list_views"),
      setup: z.string().optional().describe("Name of an export setup saved in the project. Default: the one in use"),
      viewsAsXrefs: z
        .boolean()
        .optional()
        .describe("For sheets: save each view as its own DWG, referenced by the sheet's. Default: all in one file"),
      ...exportOptions,
    },
    async (args) => runRevitCommand("export_dwg", args, FILE_TIMEOUT)
  );
}
