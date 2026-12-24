import { z } from "zod";
import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { listConnections, NOT_CONNECTED } from "../utils/connectionInfo.js";
import { chooseRevit, getChosenPid } from "../utils/revitChoice.js";
import { runRevitCommand } from "../utils/runRevitCommand.js";

export function registerChooseRevitTool(server: McpServer) {
  server.tool(
    "choose_revit",
    "List the Revits connected to AZAMCP, with the title of each window, which names its open model; or pick the one that all the other tools use from now on. Only needed when more than one is connected. If the user didn't say which model they mean, ask.",
    { pid: z.number().int().optional().describe("The Revit to use, from the list. Omit it to only list them") },
    async ({ pid }) => {
      const connections = listConnections();
      if (connections.length === 0) {
        return { content: [{ type: "text", text: NOT_CONNECTED }], isError: true };
      }

      const known = pid === undefined || connections.some((revit) => revit.pid === pid);
      if (pid !== undefined && known) {
        chooseRevit(pid);
      }

      const revits = await Promise.all(
        connections.map(async (revit) => {
          const status = await runRevitCommand("get_revit_status", {}, { skipQueue: true, revit });
          return {
            pid: revit.pid,
            revitVersion: revit.revitVersion,
            ...(status.isError
              ? { error: status.content[0].text }
              : { window: JSON.parse(status.content[0].text).window }),
            chosen: revit.pid === getChosenPid() || connections.length === 1,
          };
        })
      );
      const list = JSON.stringify(revits, null, 2);
      return {
        content: [{ type: "text", text: known ? list : `No connected Revit has pid ${pid}. Connected:\n${list}` }],
        isError: !known,
      };
    }
  );
}
