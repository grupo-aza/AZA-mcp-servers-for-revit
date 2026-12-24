import { z } from "zod";
import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { runRevitCommand } from "../utils/runRevitCommand.js";

export function registerAlignViewsOnSheetsTool(server: McpServer) {
  server.tool(
    "align_views_on_sheets",
    "Move views already on sheets to where a reference view is on its sheet, so that the building stays in the same place when turning the pages, for example the plans of all floors.",
    {
      referenceViewId: z.number().int().describe("The view that is already in the right place. It doesn't move"),
      viewIds: z.array(z.number().int()).min(1).max(100),
      by: z
        .enum(["model", "center"])
        .optional()
        .describe("model (default): the same point of the building at the same place; needs the same scale and direction. center: the middle of the views"),
    },
    async (args) => runRevitCommand("align_views_on_sheets", args)
  );
}
