import { z } from "zod";
import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { runRevitCommand } from "../utils/runRevitCommand.js";

export function registerDimensionRoomsTool(server: McpServer) {
  server.tool(
    "dimension_rooms",
    "Dimension the clear width and length inside the rooms of a plan, from wall face to wall face, away from the room tags. An L-shaped room is measured where it is longest. The reply says which rooms couldn't be dimensioned and why. Running it again adds the dimensions again.",
    {
      viewId: z.number().int().optional().describe("A plan. Default: the open view"),
      roomIds: z.array(z.number().int()).optional().describe("Default: every room the plan shows"),
      dimensionTypeId: z.number().int().optional().describe("Linear type, from list_annotation_types. Default: the project's"),
    },
    async (args) => runRevitCommand("dimension_rooms", args)
  );
}
