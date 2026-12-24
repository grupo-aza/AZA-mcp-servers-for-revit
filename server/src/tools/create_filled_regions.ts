import { z } from "zod";
import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { POINTS_HELP } from "../utils/annotation.js";
import { modelPoint } from "../utils/pointMm.js";
import { runRevitCommand } from "../utils/runRevitCommand.js";

export function registerCreateFilledRegionsTool(server: McpServer) {
  server.tool(
    "create_filled_regions",
    `Draw filled (hatched) regions, which show in one view only. ${POINTS_HELP}`,
    {
      viewId: z.number().int().optional().describe("Default: the open view"),
      regions: z
        .array(
          z.object({
            boundary: z.array(modelPoint).min(3).max(500).describe("Corners in order; the last is joined to the first. Edges can't cross"),
            holes: z.array(z.array(modelPoint).min(3)).optional().describe("Areas inside the boundary to leave empty"),
            typeId: z.number().int().optional().describe("From list_annotation_types with include filledRegions. Default: the project's"),
          })
        )
        .min(1)
        .max(100),
    },
    async (args) => runRevitCommand("create_filled_regions", args)
  );
}
