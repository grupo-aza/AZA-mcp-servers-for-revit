import { z } from "zod";
import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { EXPORT_HELP, exportOptions, FILE_TIMEOUT } from "../utils/files.js";
import { runRevitCommand } from "../utils/runRevitCommand.js";

export function registerExportPdfTool(server: McpServer) {
  server.tool(
    "export_pdf",
    `Export sheets and views to PDF at full scale, on the size of each sheet. Needs Revit 2022 or later. Files are named 'number - name'. ${EXPORT_HELP}`,
    {
      viewIds: z.array(z.number().int()).min(1).max(300).describe("Sheets or views, from list_views"),
      combine: z.boolean().optional().describe("One PDF with everything. Default: one PDF for each sheet or view"),
      fileName: z.string().optional().describe("With combine: name of the PDF. Default: the model's name"),
      color: z.enum(["color", "grayscale", "blackAndWhite"]).optional().describe("Default: color"),
      ...exportOptions,
    },
    async (args) => runRevitCommand("export_pdf", args, FILE_TIMEOUT)
  );
}
