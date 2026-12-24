import { AsyncLocalStorage } from "async_hooks";
import { z } from "zod";
import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";

const rehearsing = new AsyncLocalStorage<boolean>();

/** True while a tool runs with dryRun, so every command it sends to Revit is a rehearsal. */
export const isDryRun = () => rehearsing.getStore() === true;

const dryRun = z
  .boolean()
  .default(false)
  .describe(
    "Rehearse only: Revit makes the change, reports in modelChanges what would be added, modified and deleted, and rolls it all back. Use it first when the user asks for a preview, and before deleting elements or changing many at once; then show the user the result and repeat without dryRun once they agree. Element ids created by a rehearsal are not valid afterwards."
  );

/** A view of the server that gives every tool registered through it a dryRun option. */
export function addDryRunOption(server: McpServer): McpServer {
  const tool = (
    name: string,
    description: string,
    schema: z.ZodRawShape,
    run: (args: any, extra: any) => Promise<any>
  ) =>
    server.tool(name, description, { ...schema, dryRun }, async ({ dryRun, ...args }: any, extra: any) => {
      if (!dryRun) {
        return run(args, extra);
      }

      const result = await rehearsing.run(true, () => run(args, extra));
      if (!result.isError && result.content[0]?.type === "text") {
        result.content[0].text = `REHEARSAL: the model is unchanged. This is what would happen:\n${result.content[0].text}`;
      }
      return result;
    });

  return { tool } as unknown as McpServer;
}
