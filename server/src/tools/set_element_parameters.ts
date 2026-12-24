import { z } from "zod";
import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { runRevitCommand } from "../utils/runRevitCommand.js";

export function registerSetElementParametersTool(server: McpServer) {
  server.tool(
    "set_element_parameters",
    "Write parameter values on Revit elements or types, then read each one back from the model. Changes that fail don't stop the others: check 'written' and 'error' in every result, and tell the user which ones failed. 'before' and 'after' are the values as Revit displays them; confirm that 'after' is what the user meant, especially the unit.",
    {
      changes: z
        .array(
          z.object({
            elementId: z
              .number()
              .int()
              .describe("Id of the element. To set a type parameter, use the type's id; every element of that type changes."),
            parameter: z
              .string()
              .describe(
                "Name as shown in Revit, in Revit's language (e.g. 'Comentários'), the built-in name (e.g. 'ALL_MODEL_INSTANCE_COMMENTS') or a shared parameter's GUID"
              ),
            value: z
              .union([z.string(), z.number(), z.boolean(), z.null()])
              .describe(
                "Text for text parameters; true or false for Yes/No; an element id for parameters that point to an element, such as a material or level. For lengths, slopes and other quantities, prefer text with the unit, as typed in Revit ('25 mm'); a plain number is taken in the unit the project displays. null clears text and element references."
              ),
          })
        )
        .min(1)
        .max(500)
        .describe("The values to write"),
    },
    async (args) => runRevitCommand("set_element_parameters", args)
  );
}
