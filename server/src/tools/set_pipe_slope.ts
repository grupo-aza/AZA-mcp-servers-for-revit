import { z } from "zod";
import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { runRevitCommand } from "../utils/runRevitCommand.js";

export function registerSetPipeSlopeTool(server: McpServer) {
  server.tool(
    "set_pipe_slope",
    "Give a slope (caimento) to horizontal pipes that are already in the model and connected to each other. The outlet stays where it is and the run rises going upstream. Branches connected to it rise along, and vertical pipes get shorter or longer to keep fixtures in place. Fittings are kept. If anything can't stay connected, everything is undone and the error says where. Rehearse with dryRun first and look at the result with get_view_image.",
    {
      pipeIds: z.array(z.number().int()).min(1).max(200).describe("Horizontal pipes of one run. Leave vertical pipes out"),
      slope: z.number().positive().max(20).describe("In %. Ask the user; don't assume a value"),
      outlet: z
        .object({ x: z.number(), y: z.number(), z: z.number() })
        .describe("Where the run ends downstream, in mm: the position get_connectors gives for that end of its last pipe"),
    },
    async (args) => runRevitCommand("set_pipe_slope", args)
  );
}
