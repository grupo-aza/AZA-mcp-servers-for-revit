import { z } from "zod";
import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { runRevitCommand } from "../utils/runRevitCommand.js";

export function registerJoinElementsTool(server: McpServer) {
  server.tool(
    "join_elements",
    "Join or unjoin the geometry of walls, floors, columns, beams and roofs that touch, as Revit's Join Geometry does, or set which one cuts the other.",
    {
      operation: z
        .enum(["join", "unjoin", "firstCuts"])
        .describe("firstCuts joins the pair if needed and makes 'first' cut 'second', e.g. a column through a wall"),
      pairs: z
        .array(z.object({ first: z.number().int(), second: z.number().int() }))
        .min(1)
        .max(500)
        .describe("Ids of the elements, two by two"),
    },
    async (args) => runRevitCommand("join_elements", args)
  );
}
