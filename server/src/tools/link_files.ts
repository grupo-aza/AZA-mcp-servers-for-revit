import { z } from "zod";
import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { FILE_TIMEOUT } from "../utils/files.js";
import { runRevitCommand } from "../utils/runRevitCommand.js";

export function registerLinkFilesTool(server: McpServer) {
  server.tool(
    "link_files",
    "Link Revit models (.rvt), IFC or DWG/DXF files to the open model. Revit keeps the file's full path, so it has to stay there. For an IFC, Revit also needs a converted model, which is saved beside it as '.ifc.RVT', even in a rehearsal.",
    {
      files: z
        .array(
          z.object({
            path: z.string().describe("Full path of the file"),
            sharedCoordinates: z
              .boolean()
              .optional()
              .describe("Place it by shared coordinates. Default: its origin on this model's origin"),
            viewId: z.number().int().optional().describe("DWG: a plan of the level to place it on. Default: the open view"),
            onlyInView: z.boolean().optional().describe("DWG: show it in that view only"),
          })
        )
        .min(1)
        .max(20),
    },
    async (args) => runRevitCommand("link_files", args, FILE_TIMEOUT)
  );
}
