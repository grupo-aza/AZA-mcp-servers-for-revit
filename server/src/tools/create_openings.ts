import { z } from "zod";
import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { modelPoint, planPoint } from "../utils/pointMm.js";
import { runRevitCommand } from "../utils/runRevitCommand.js";

export function registerCreateOpeningsTool(server: McpServer) {
  server.tool(
    "create_openings",
    "Cut rectangular openings in walls, openings of any straight-sided shape in floors, roofs and ceilings, and shafts through all the floors between two levels. In mm, in the project's coordinates. For doors and windows, use create_point_based_element instead.",
    {
      openings: z
        .array(
          z.object({
            hostId: z.number().int().optional().describe("Wall, floor, roof or ceiling to cut. Leave out for a shaft"),
            from: modelPoint.optional().describe("Walls: a corner of the opening, with z"),
            to: modelPoint.optional().describe("Walls: the opposite corner, with z"),
            points: z.array(planPoint).min(3).optional().describe("Shafts, floors, roofs and ceilings: the outline seen from above"),
            squareToFace: z.boolean().optional().describe("Sloped roofs and floors: cut square to the face. Default: straight down"),
            bottomLevel: z.string().optional().describe("Shafts: name or id"),
            topLevel: z.string().optional().describe("Shafts: name or id"),
            bottomOffset: z.number().optional().describe("Shafts: from bottomLevel, negative to go below it. A shaft only cuts the floors it goes all the way through"),
            topOffset: z.number().optional().describe("Shafts: from topLevel"),
          })
        )
        .min(1)
        .max(100),
    },
    async (args) => runRevitCommand("create_openings", args)
  );
}
