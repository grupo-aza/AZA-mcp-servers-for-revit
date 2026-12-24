import { z } from "zod";
import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { runRevitCommand } from "../utils/runRevitCommand.js";

export function registerCheckPipeNetworkTool(server: McpServer) {
  server.tool(
    "check_pipe_network",
    "Check a drainage network without changing it: horizontal pipes flat or below the minimum slope, low points where water would stay, and open ends. Give systemTypes for every pipe of those systems, or elementIds for the networks connected to them. It can't tell which way the flow should go, only that a pipe is sloped.",
    {
      systemTypes: z.array(z.string()).min(1).max(20).optional().describe("Names or ids of piping system types; a wrong name lists the ones in the model"),
      elementIds: z.array(z.number().int()).min(1).max(100).optional().describe("Pipes or fittings; everything connected to them is checked, up to fixtures and equipment"),
      minSlopes: z
        .array(
          z.object({
            upToDiameter: z.number().positive().optional().describe("Largest nominal diameter in mm this applies to. Leave out for all larger ones"),
            slope: z.number().min(0).max(20).describe("In %"),
          })
        )
        .min(1)
        .max(20)
        .describe("Minimum slopes. Ask the user which to use; don't assume values"),
    },
    async (args) => runRevitCommand("check_pipe_network", args)
  );
}
