import { z } from "zod";
import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { runRevitCommand } from "../utils/runRevitCommand.js";

export function registerCreateSheetsTool(server: McpServer) {
  server.tool(
    "create_sheets",
    "Create sheets with a title block. Returns 'area', the rectangle in mm that the title block takes up, for choosing where place_views_on_sheet puts the views. Fill in the title block's fields with set_element_parameters on the sheet.",
    {
      sheets: z
        .array(
          z.object({
            number: z.string().optional().describe("Must be unique. Revit continues the last number if omitted"),
            name: z.string().optional(),
            collection: z.string().optional().describe("Name or id of an existing sheet collection (Revit 2025+). Create it with set_sheet_collections"),
            titleBlockTypeId: z
              .number()
              .int()
              .optional()
              .describe("From list_views with include titleBlocks. Default: the project's"),
          })
        )
        .min(1)
        .max(100),
    },
    async (args) => runRevitCommand("create_sheets", args)
  );
}
