import { z } from "zod";
import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { planPoint } from "../utils/pointMm.js";
import { runRevitCommand } from "../utils/runRevitCommand.js";

export function registerCreateRailingsTool(server: McpServer) {
  server.tool(
    "create_railings",
    "Create guardrails and handrails: along a path, such as a balcony's edge, or on both sides of a stair or ramp. In mm. Returns the height each type has: tell the user if it is less than the rule asks for.",
    {
      railings: z
        .array(
          z.object({
            typeId: z.number().int().describe("From get_available_family_types with OST_StairsRailing"),
            hostId: z.number().int().optional().describe("Stair or ramp"),
            position: z.enum(["treads", "stringer"]).optional().describe("On a stair. Default: treads"),
            replace: z.boolean().optional().describe("Delete the railings the stair or ramp already has"),
            level: z.string().optional().describe("With path: name or id"),
            offset: z.number().optional().describe("With path: height of its base above the level"),
            path: z
              .object({ points: z.array(planPoint).min(2), closed: z.boolean().optional() })
              .optional()
              .describe("Instead of hostId: joined by straight lines"),
            flip: z.boolean().optional().describe("Put the rails on the other side of the line"),
          })
        )
        .min(1)
        .max(100),
    },
    async (args) => runRevitCommand("create_railings", args)
  );
}
