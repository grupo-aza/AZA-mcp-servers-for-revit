import { z } from "zod";
import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { runRevitCommand } from "../utils/runRevitCommand.js";

export function registerSetTypeLayersTool(server: McpServer) {
  server.tool(
    "set_type_layers",
    "Set the layers of a wall, floor, roof or ceiling type, normally on a new type copied from it. Give all the layers, not only those that change: read them with get_type_layers first.",
    {
      types: z
        .array(
          z.object({
            typeId: z.number().int().describe("Type to copy, or to change"),
            newName: z.string().optional().describe("Name of the new type. The given one stays as it is. Use it on elements with change_element_type"),
            changeOriginal: z.boolean().optional().describe("Instead of newName: change the type itself, and so every element that has it. Only if the user agrees"),
            layers: z
              .array(
                z.object({
                  function: z.enum(["structure", "substrate", "insulation", "finish1", "finish2", "membrane"]),
                  thickness: z.number().min(0).describe("In mm. 0 for a membrane, and only for it"),
                  material: z.string().optional().describe("Name or id of a material in the model"),
                  core: z.boolean().optional().describe("Whether it is in the core. Default: the structure layers and what is between them"),
                  variable: z.boolean().optional().describe("Floors and roofs: the one layer that takes up the slope"),
                })
              )
              .min(1)
              .max(50)
              .describe("Walls: from the exterior to the interior. Others: from top to bottom"),
          })
        )
        .min(1)
        .max(50),
    },
    async (args) => runRevitCommand("set_type_layers", args)
  );
}
