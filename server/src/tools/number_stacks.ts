import { z } from "zod";
import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { runRevitCommand } from "../utils/runRevitCommand.js";

export function registerNumberStacksTool(server: McpServer) {
  server.tool(
    "number_stacks",
    "Name vertical pipe stacks (prumadas), such as TQ-1 and TV-1: every piece of a stack on every floor gets the same name in a text parameter. Numbers go from left to right, top to bottom of the plan. Stacks already named keep their name, also for new pieces. A stack whose pieces have different names is left as it is and listed in conflicts.",
    {
      groups: z
        .array(
          z.object({
            systemTypes: z.array(z.string()).min(1).max(20).describe("Names or ids of piping system types; a wrong name lists the ones in the model"),
            prefix: z.string().describe("For example 'TQ-' for soil stacks, 'TV-' for vents, 'AP-' for rainwater, 'TG-' for kitchen waste"),
          })
        )
        .min(1)
        .max(20),
      parameterName: z.string().optional().describe("Text parameter of the pipes. Default: 'Coluna'"),
      minHeight: z.number().positive().optional().describe("Stacks shorter than this, in mm, are skipped, such as the pipe up to a sink. Default: 2000"),
      startOver: z.boolean().optional().describe("Number everything again, replacing existing names. Only if the user asked"),
    },
    async (args) => runRevitCommand("number_stacks", args)
  );
}
