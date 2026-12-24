import { z } from "zod";
import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { planPoint } from "../utils/pointMm.js";
import { runRevitCommand } from "../utils/runRevitCommand.js";

export function registerCreateRoomSeparatorsTool(server: McpServer) {
  server.tool(
    "create_room_separators",
    "Draw room separation lines, which divide a space into rooms where there is no wall, such as living and dining. In mm. They must reach the walls to divide anything. Returns the level's rooms with their new areas; place the missing ones with create_room.",
    {
      viewId: z.number().int().optional().describe("A floor or ceiling plan of the level. Default: the open view"),
      lines: z
        .array(z.object({ points: z.array(planPoint).min(2), closed: z.boolean().optional().describe("Join the last point to the first") }))
        .min(1)
        .max(200),
    },
    async (args) => runRevitCommand("create_room_separators", args)
  );
}
