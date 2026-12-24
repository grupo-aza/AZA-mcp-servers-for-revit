import { z } from "zod";
import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { runRevitCommand } from "../utils/runRevitCommand.js";
import { stairLimits } from "../utils/stairLimits.js";

export function registerCheckStairsTool(server: McpServer) {
  server.tool(
    "check_stairs",
    "Check risers, treads, two risers plus a tread, run widths and the height between landings of the stairs, by default with NBR 9050. Lists the problems of each stair. It doesn't check handrails, headroom or exit capacity.",
    {
      stairIds: z.array(z.number().int()).optional().describe("Default: every stair in the model"),
      limits: stairLimits.optional(),
    },
    async (args) => runRevitCommand("check_stairs", args)
  );
}
