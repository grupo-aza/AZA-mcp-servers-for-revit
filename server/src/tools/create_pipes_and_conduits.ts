import { z } from "zod";
import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { runRevitCommand } from "../utils/runRevitCommand.js";

const point = z.object({
  x: z.number().describe("X in mm"),
  y: z.number().describe("Y in mm"),
  z: z.number().describe("Z in mm, from the project's internal origin, not from the level"),
});

export function registerCreatePipesAndConduitsTool(server: McpServer) {
  server.tool(
    "create_pipes_and_conduits",
    "Create straight pipes (tubos) or conduits (eletrodutos) in Revit and join them. Where segments meet at the same point, or a pipe ends on the middle of another, the matching fitting is added: elbow, tee, cross, transition when the diameter changes on a straight run, or union. To reach a fixture or equipment, call get_connectors, start or end a segment exactly at the connector and leave it in its direction, and give the element in connectToIds. Either all segments are created or none; fittings that fail are listed in junctions with the reason, and the segments stay. Slope comes from the z of start and end. If the type or system isn't known, leave it out: the error lists the ones in the model with their ids.",
    {
      kind: z.enum(["pipe", "conduit"]).describe("What to create; use one call for each"),
      typeId: z.number().int().optional().describe("Id of the pipe type or conduit type"),
      typeName: z.string().optional().describe("Name of the type, as 'Type' or 'Family: Type', when the id isn't known"),
      systemTypeId: z.number().int().optional().describe("Pipes only: id of the piping system type, e.g. cold water"),
      systemTypeName: z.string().optional().describe("Pipes only: name of the piping system type, when the id isn't known"),
      levelId: z
        .number()
        .int()
        .optional()
        .describe("Reference level. By default, the highest level at or below the lowest point"),
      diameter: z
        .number()
        .positive()
        .optional()
        .describe("Nominal diameter in mm for every segment that doesn't set its own. It must be a size the type offers; the error lists them"),
      segments: z
        .array(
          z.object({
            start: point,
            end: point,
            diameter: z.number().positive().optional().describe("Nominal diameter in mm for this segment"),
          })
        )
        .min(1)
        .max(200)
        .describe("Straight centre-line segments. Give the exact same coordinates to ends that should be joined"),
      addFittings: z.boolean().default(true).describe("Join the segments with fittings where they meet"),
      connectToIds: z
        .array(z.number().int())
        .optional()
        .describe("Existing pipes, conduits, fixtures or equipment the new segments should also be joined to where they touch. A pipe touched in the middle is split in two"),
    },
    async (args) => runRevitCommand("create_pipes_and_conduits", args)
  );
}
