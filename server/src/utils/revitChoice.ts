import { hasOldPlugin, listConnections, NOT_CONNECTED, type RevitConnection } from "./connectionInfo.js";

let chosenPid: number | undefined;

export function chooseRevit(pid: number) {
  chosenPid = pid;
}

export function getChosenPid() {
  return chosenPid;
}

/** The Revit that commands go to. Throws rather than guess, because the wrong one means changing the wrong model. */
export function findRevit(): RevitConnection {
  const connections = listConnections();
  if (chosenPid !== undefined) {
    const chosen = connections.find((revit) => revit.pid === chosenPid);
    if (chosen) {
      return chosen;
    }

    if (connections.length > 0) {
      throw new Error("The Revit chosen earlier was closed or disconnected. Call choose_revit to see the others and pick one.");
    }
  }

  if (connections.length > 1) {
    throw new Error(
      `${connections.length} Revits are connected, and nothing was sent to any of them. Call choose_revit to see which model each has open and pick one.`
    );
  }

  if (connections.length === 0) {
    throw new Error(
      hasOldPlugin()
        ? "The AZAMCP plugin in Revit is older than this MCP server, so they can't talk. Close Revit and run the AZAMCP installer again."
        : NOT_CONNECTED
    );
  }

  return connections[0];
}
