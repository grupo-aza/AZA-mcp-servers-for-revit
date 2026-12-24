import { z } from "zod";
import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { runRevitCommand } from "../utils/runRevitCommand.js";

export function registerInsertOnPipesTool(server: McpServer) {
  server.tool(
    "insert_on_pipes",
    "Put valves (registros) and other accessories in the middle of pipes: the pipe is split and both sides are connected. The family needs two pipe connectors in line and the pipe's diameter. All items are inserted or none.",
    {
      items: z
        .array(
          z.object({
            pipeId: z.number().int(),
            typeId: z.number().int().describe("Family type id, from get_available_family_types"),
            point: z
              .object({ x: z.number(), y: z.number(), z: z.number() })
              .describe("Middle of the accessory, in mm, within 50 mm of the pipe's centre line"),
            rotation: z.number().optional().describe("Degrees around the pipe, to turn a handle. Default: 0"),
          })
        )
        .min(1)
        .max(100),
    },
    async (args) => runRevitCommand("insert_on_pipes", args)
  );
}
