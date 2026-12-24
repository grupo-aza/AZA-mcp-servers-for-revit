import { z } from "zod";
import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { withRevitConnection } from "../utils/ConnectionManager.js";

const transactionModeSchema = z
  .enum(["auto", "none"])
  .default("auto")
  .describe(
    "How the snippet should interact with Revit transactions. Use 'auto' to wrap the snippet in a transaction, or 'none' when the called code manages its own transactions."
  );

export function registerSendCodeToRevitTool(server: McpServer) {
  server.tool(
    "send_code_to_revit",
    "Send C# code to Revit for execution. The code will be inserted into a template with access to the Revit Document and parameters. Your code should be written to work within the Execute method of the template. Check any API member you are not certain about with get_api_help first. Errors, warnings and dialogs Revit raises while it runs come back in the reply instead of stopping Revit; an error undoes the change.",
    {
      code: z
        .string()
        .describe(
          "The C# code to execute in Revit. This code will be inserted into the Execute method of a template with access to Document and parameters."
        ),
      parameters: z
        .array(z.string())
        .optional()
        .describe(
          "Optional execution parameters that will be passed to your code"
        ),
      transactionMode: transactionModeSchema,
      timeoutMinutes: z
        .number()
        .min(1)
        .max(60)
        .default(2)
        .describe("How long to wait for the code to finish. Raise it for work over the whole model; Revit doesn't respond to the user meanwhile."),
    },
    async (args, extra) => {
      const params = {
        code: args.code,
        parameters: args.parameters || [],
        transactionMode: args.transactionMode,
      };

      try {
        const response = await withRevitConnection(async (revitClient) => {
          return await revitClient.sendCommand("send_code_to_revit", params, args.timeoutMinutes);
        });

        // Compile errors and exceptions thrown by the snippet come back as a normal response.
        if (response?.success === false) {
          return {
            content: [
              {
                type: "text",
                text: `Code execution failed: ${response.errorMessage}`,
              },
            ],
            isError: true,
          };
        }

        // With transactionMode "none" the snippet can end normally although Revit refused one of its transactions.
        const rejected: string[] = response?.revitMessages?.errors ?? [];
        if (rejected.length > 0) {
          return {
            content: [
              {
                type: "text",
                text: `The code ran to the end, but Revit rejected and rolled back at least one transaction: ${rejected.join(" | ")}\nWhat it returned: ${JSON.stringify(response, null, 2)}`,
              },
            ],
            isError: true,
          };
        }

        return {
          content: [
            {
              type: "text",
              text: `Code execution successful!\nResult: ${JSON.stringify(
                response,
                null,
                2
              )}`,
            },
          ],
        };
      } catch (error) {
        return {
          content: [
            {
              type: "text",
              text: `Code execution failed: ${
                error instanceof Error ? error.message : String(error)
              }`,
            },
          ],
          isError: true,
        };
      }
    }
  );
}
