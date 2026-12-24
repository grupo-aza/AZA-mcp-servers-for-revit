import { z } from "zod";
import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { runRevitCommand } from "../utils/runRevitCommand.js";

export function registerGetTypeLayersTool(server: McpServer) {
  server.tool(
    "get_type_layers",
    "Read the layers of wall, floor, roof and ceiling types: function, thickness in mm, material, and which are in the core. Walls go from the exterior to the interior, the others from top to bottom.",
    {
      ids: z.array(z.number().int()).min(1).max(200).describe("Types, or elements of those types"),
    },
    async (args) => runRevitCommand("get_type_layers", args)
  );
}
