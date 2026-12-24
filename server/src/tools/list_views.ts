import { z } from "zod";
import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { runRevitCommand } from "../utils/runRevitCommand.js";

export function registerListViewsTool(server: McpServer) {
  server.tool(
    "list_views",
    "List the model's views and sheets, with which sheet each view is on and where. Since Revit 2025, sheets in different collections can have the same number: check 'collection' and use the id. It also lists what you need before creating them: view templates, view types, title blocks and levels. Positions on sheets and elevations are in mm.",
    {
      include: z
        .array(z.enum(["views", "sheets", "templates", "viewTypes", "titleBlocks", "levels"]))
        .optional()
        .describe("What to list. Default: views and sheets"),
      search: z.string().optional().describe("Only items whose name, or sheet number, contains this text"),
      limit: z.number().int().min(1).max(1000).optional().describe("Most items per list (default 200). 'total' says how many there are"),
      startIndex: z.number().int().min(0).optional().describe("Where to start, to continue a long list: the 'nextStart' of the previous reply"),
    },
    async (args) => runRevitCommand("list_views", args)
  );
}
