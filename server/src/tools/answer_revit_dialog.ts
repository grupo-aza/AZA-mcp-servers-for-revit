import { z } from "zod";
import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { runRevitCommand } from "../utils/runRevitCommand.js";

export function registerAnswerRevitDialogTool(server: McpServer) {
  server.tool(
    "answer_revit_dialog",
    "Press a button of the dialog that is blocking Revit. Call get_revit_status first and read what the dialog says. You may answer without asking the user, but choose the button that keeps their work: never one that discards unsaved changes, deletes elements, detaches a model or accepts terms unless the user asked for it. Then tell the user what the dialog said and what you pressed.",
    {
      title: z.string().describe("Title of the dialog, exactly as get_revit_status gave it. Nothing is pressed if another dialog is open by now."),
      button: z.string().describe("Text of the button, exactly as get_revit_status gave it"),
    },
    async (args) => runRevitCommand("answer_revit_dialog", args, { skipQueue: true })
  );
}
