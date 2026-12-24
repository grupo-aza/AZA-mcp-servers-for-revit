import { z } from "zod";
import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { modelPoint, planPoint } from "../utils/pointMm.js";
import { runRevitCommand } from "../utils/runRevitCommand.js";

export function registerTransformElementsTool(server: McpServer) {
  server.tool(
    "transform_elements",
    "Move, copy, rotate, mirror, pin or unpin elements, all together. In mm and degrees, in the project's coordinates. Elements that depend on others, such as doors in a wall, move with them. Pinned elements are refused.",
    {
      elementIds: z.array(z.number().int()).min(1).max(1000),
      operation: z.enum(["move", "copy", "rotate", "mirror", "pin", "unpin"]),
      vector: modelPoint.optional().describe("move, copy: how far to go in each direction"),
      copies: z.number().int().min(1).max(500).optional().describe("copy: how many, each one vector after the last (default 1)"),
      angle: z.number().optional().describe("rotate: degrees, counterclockwise seen from above"),
      center: planPoint.optional().describe("rotate: point to turn around. Default: the element's insertion point, or the middle of all of them"),
      axisFrom: planPoint.optional().describe("mirror: one point of the mirror line on the plan"),
      axisTo: planPoint.optional().describe("mirror: another point of the mirror line"),
      keepOriginal: z.boolean().optional().describe("mirror: true makes a mirrored copy; false (default) flips the elements themselves"),
    },
    async (args) => runRevitCommand("transform_elements", args)
  );
}
