import { z } from "zod";
import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { runRevitCommand } from "../utils/runRevitCommand.js";

export function registerFindOverlappingAnnotationsTool(server: McpServer) {
  server.tool(
    "find_overlapping_annotations",
    "Find tags, texts and dimension values that cover each other in views, and views and schedules that do on sheets, without changing anything. Leaders don't count, nor does what is drawn in the model. Use it before exporting, then move one of each pair with transform_elements and check again.",
    {
      viewIds: z.array(z.number().int()).max(50).optional().describe("Views or sheets. Default: the open one. A sheet's check doesn't look inside its views"),
      tolerance: z.number().min(0).optional().describe("Overlaps up to this, in mm on paper, are only touching. Default: 0.3"),
      limit: z.number().int().min(1).max(1000).optional().describe("Most pairs per view, worst first. Default: 100"),
    },
    async (args) => runRevitCommand("find_overlapping_annotations", args)
  );
}
