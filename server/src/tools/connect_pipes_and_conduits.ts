import { z } from "zod";
import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { runRevitCommand } from "../utils/runRevitCommand.js";

export function registerConnectPipesAndConduitsTool(server: McpServer) {
  server.tool(
    "connect_pipes_and_conduits",
    "Add the fittings between pipes or conduits that are already in the Revit model. The fitting follows from the geometry: elbow, tee, cross, transition or union. Open ends must be at the same point (within 1 mm), or one pipe must end on the middle of another, which is then split in two. It doesn't move or extend anything to make ends meet; the error lists where the open ends are.",
    {
      elementIds: z.array(z.number().int()).min(2).describe("Ids of the pipes or conduits to join to each other"),
    },
    async (args) => runRevitCommand("connect_pipes_and_conduits", args)
  );
}
