import { withRevitConnection } from "./ConnectionManager.js";
import type { RevitConnection } from "./connectionInfo.js";
import { reportsFailure } from "./toolResults.js";

/** Sends one command to Revit and turns its reply, or its failure, into a tool result. */
export async function runRevitCommand(
  command: string,
  params: Record<string, unknown>,
  options?: { skipQueue?: boolean; revit?: RevitConnection; timeoutMinutes?: number }
) {
  try {
    const response = await withRevitConnection(
      (revitClient) => revitClient.sendCommand(command, params, options?.timeoutMinutes),
      options
    );
    return {
      content: [{ type: "text" as const, text: JSON.stringify(response, null, 2) }],
      isError: reportsFailure(response),
    };
  } catch (error) {
    const message = error instanceof Error ? error.message : String(error);
    return {
      content: [{ type: "text" as const, text: `${command} failed: ${message}` }],
      isError: true,
    };
  }
}
