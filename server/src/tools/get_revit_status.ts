import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { runRevitCommand } from "../utils/runRevitCommand.js";

export function registerGetRevitStatusTool(server: McpServer) {
  server.tool(
    "get_revit_status",
    "Find out why Revit isn't answering, without taking control of the user's screen: which dialog is open and blocking it, with its text, its buttons and a picture, or which command is still running. It answers even while Revit is stuck. Call it whenever a command times out or the user mentions an error in Revit. Answer the dialog with answer_revit_dialog. lastMessageFromRevit is the last message Revit showed, which may belong to an earlier dialog.",
    {},
    async () => {
      const result = await runRevitCommand("get_revit_status", {}, { skipQueue: true });
      if (result.isError) {
        return result;
      }

      const { image, ...status } = JSON.parse(result.content[0].text);
      const text = { type: "text" as const, text: JSON.stringify(status, null, 2) };
      return {
        content: image ? [text, { type: "image" as const, data: image, mimeType: "image/png" }] : [text],
      };
    }
  );
}
