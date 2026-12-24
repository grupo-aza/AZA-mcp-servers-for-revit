import { z } from "zod";
import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { planPoint } from "../utils/pointMm.js";
import { runRevitCommand } from "../utils/runRevitCommand.js";
import { stairLimits } from "../utils/stairLimits.js";

export function registerCreateStairsTool(server: McpServer) {
  server.tool(
    "create_stairs",
    "Create stairs between two levels: one straight run, two runs in a row with a landing, or two runs in an L or a U. In mm. Without risers and tread, they are chosen to fit the limits. Returns the measures and what is outside the limits. The slab isn't cut: use create_openings.",
    {
      stairs: z
        .array(
          z.object({
            bottomLevel: z.string().describe("Name or id"),
            topLevel: z.string().describe("Name or id"),
            bottomOffset: z.number().optional().describe("From bottomLevel"),
            topOffset: z.number().optional().describe("From topLevel"),
            typeId: z.number().int().optional().describe("From get_available_family_types with OST_Stairs. Default: the project's"),
            shape: z.enum(["straight", "landing", "l", "u"]).optional().describe("Default: straight. landing: two runs in a row"),
            start: planPoint.describe("Middle of the first riser"),
            direction: z.number().optional().describe("Where the first run climbs to: 0 is +X, 90 is +Y. Default: 0"),
            width: z.number().min(300).optional().describe("Default: 1200"),
            risers: z.number().int().min(2).max(200).optional().describe("In all. Default: the fewest that fit the limits"),
            tread: z.number().positive().optional(),
            firstRunRisers: z.number().int().min(2).optional().describe("Risers up to the landing. Default: half"),
            landingLength: z.number().positive().optional().describe("With shape landing. Default: the width, which is also what l and u have"),
            gap: z.number().min(0).optional().describe("With shape u: between the two runs. Default: 100"),
            turn: z.enum(["left", "right"]).optional().describe("With l and u, seen going up. Default: left"),
            railings: z.boolean().optional().describe("Keep the railings Revit adds. Default: true"),
          })
        )
        .min(1)
        .max(20),
      limits: stairLimits.optional(),
    },
    async (args) => runRevitCommand("create_stairs", args)
  );
}
