import os from "os";
import path from "path";

/** %LOCALAPPDATA%\AZAMCP: files that belong to this Windows user and this machine. */
export function getAppDataDirectory(): string {
  const localAppData =
    process.env.LOCALAPPDATA ?? path.join(os.homedir(), "AppData", "Local");
  return path.join(localAppData, "AZAMCP");
}
