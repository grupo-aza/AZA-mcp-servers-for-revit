import { z } from "zod";
import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { runRevitCommand } from "../utils/runRevitCommand.js";

export function registerSetSheetCollectionsTool(server: McpServer) {
  server.tool(
    "set_sheet_collections",
    "Create or rename sheet collections and move sheets into or out of them. Needs Revit 2025 or newer. Two sheets can only have the same number in different collections. Returns every collection with its sheets.",
    {
      collections: z
        .array(
          z.object({
            collection: z.string().describe("Name or id. A name that doesn't exist creates a collection"),
            newName: z.string().optional().describe("To rename an existing one"),
            sheetIds: z.array(z.number().int()).optional().describe("Sheets to move into it, from list_views"),
          })
        )
        .max(50)
        .optional(),
      takeOut: z.array(z.number().int()).optional().describe("Sheets to leave in no collection"),
    },
    async (args) => runRevitCommand("set_sheet_collections", args)
  );
}
