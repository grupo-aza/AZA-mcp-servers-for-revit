import { z } from "zod";
import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { POINTS_HELP } from "../utils/annotation.js";
import { modelPoint } from "../utils/pointMm.js";
import { runRevitCommand } from "../utils/runRevitCommand.js";

export function registerCreateDetailLinesTool(server: McpServer) {
  server.tool(
    "create_detail_lines",
    `Draw detail lines, which show in one view only. ${POINTS_HELP}`,
    {
      viewId: z.number().int().optional().describe("Default: the open view"),
      paths: z
        .array(
          z.object({
            points: z.array(modelPoint).min(2).max(500).describe("Joined by straight lines, in order"),
            closed: z.boolean().optional().describe("Join the last point to the first"),
            lineStyle: z
              .string()
              .optional()
              .describe("Name or id, from list_annotation_types with include lineStyles. Default: Revit's current style"),
          })
        )
        .min(1)
        .max(200),
    },
    async (args) => runRevitCommand("create_detail_lines", args)
  );
}
