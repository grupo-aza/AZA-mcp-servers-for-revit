import { z } from "zod";
import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { runRevitCommand } from "../utils/runRevitCommand.js";

export function registerConnectPipesAndConduitsTool(server: McpServer) {
  server.tool(
    "connect_pipes_and_conduits",
    "Join pipes or conduits that are already in the Revit model to each other, or to plumbing fixtures, equipment, valves, boxes and other families with connectors. Between segments, the fitting follows from the geometry: elbow, tee, cross, transition or union. Open ends must be at the same point (within 1 mm), or one pipe must end on the middle of another, which is then split in two. At a fixture, the segment must end at a free connector and arrive straight; a transition is added if the diameters differ. Use get_connectors to see where connectors are. It doesn't move or extend anything to make ends meet; the error lists where the open ends are.",
    {
      elementIds: z.array(z.number().int()).min(2).describe("Ids of the pipes or conduits to join, plus any fixtures or equipment they reach"),
    },
    async (args) => runRevitCommand("connect_pipes_and_conduits", args)
  );
}
