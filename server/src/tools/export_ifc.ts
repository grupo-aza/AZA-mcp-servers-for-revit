import { z } from "zod";
import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { EXPORT_HELP, exportOptions, FILE_TIMEOUT } from "../utils/files.js";
import { runRevitCommand } from "../utils/runRevitCommand.js";

export function registerExportIfcTool(server: McpServer) {
  server.tool(
    "export_ifc",
    `Export the model to IFC, whole or only what a view shows. ${EXPORT_HELP}`,
    {
      viewId: z.number().int().optional().describe("Export only the elements visible in this view. Default: the whole model"),
      version: z
        .enum(["IFC2x3 Coordination View 2.0", "IFC4 Reference View", "IFC4 Design Transfer View"])
        .optional()
        .describe("Default: IFC2x3 Coordination View 2.0, which most programs read"),
      baseQuantities: z.boolean().optional().describe("Include quantities such as length, area and volume"),
      fileName: z.string().optional().describe("Default: the model's name"),
      ...exportOptions,
    },
    async (args) => runRevitCommand("export_ifc", args, FILE_TIMEOUT)
  );
}
