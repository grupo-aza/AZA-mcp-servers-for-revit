import fs from "fs";
import path from "path";
import { getAppDataDirectory } from "./appData.js";

export const NOT_CONNECTED =
  "Could not connect to Revit. Make sure Revit is open and AZAMCP is connected: in Revit's Add-Ins (Complementos) tab, AZAMCP panel, click Conectar.";

/** How to reach one running Revit. */
export interface RevitConnection {
  pid: number;
  revitVersion: string;
  pipe: string;
  token: string;
}

/**
 * The Revits whose user has clicked Conectar. The plugin writes one file for each and deletes it when it
 * disconnects; the file of a Revit that crashed stays, so those whose process is gone are left out.
 */
export function listConnections(): RevitConnection[] {
  const folder = path.join(getAppDataDirectory(), "connections");
  let files: string[];
  try {
    files = fs.readdirSync(folder).filter((file) => file.endsWith(".json"));
  } catch {
    return [];
  }

  return files
    .map((file) => readConnection(path.join(folder, file)))
    .filter((revit): revit is RevitConnection => revit !== undefined && isRunning(revit.pid))
    .sort((a, b) => a.pid - b.pid);
}

/** Up to 2.0.0-beta.1 the plugin used a network port and wrote this file instead. */
export function hasOldPlugin(): boolean {
  return fs.existsSync(path.join(getAppDataDirectory(), "connection.json"));
}

function readConnection(file: string): RevitConnection | undefined {
  try {
    const raw = JSON.parse(fs.readFileSync(file, "utf8"));
    return Number.isInteger(raw.pid) && typeof raw.pipe === "string" && typeof raw.token === "string"
      ? raw
      : undefined;
  } catch {
    // Being written or deleted right now.
    return undefined;
  }
}

function isRunning(pid: number): boolean {
  try {
    process.kill(pid, 0);
    return true;
  } catch (error) {
    // Not allowed to signal it, so it exists: Revit was started as administrator.
    return (error as NodeJS.ErrnoException).code === "EPERM";
  }
}
