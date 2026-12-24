import { NOT_CONNECTED, type RevitConnection } from "./connectionInfo.js";
import { findRevit } from "./revitChoice.js";
import { RevitClientConnection } from "./SocketClient.js";

// Mutex to serialize all Revit connections - prevents race conditions
// when multiple requests are made in parallel
let connectionMutex: Promise<void> = Promise.resolve();

/**
 * 连接到Revit客户端并执行操作
 * @param operation 连接成功后要执行的操作函数
 * @returns 操作的结果
 */
export async function withRevitConnection<T>(
  operation: (client: RevitClientConnection) => Promise<T>,
  { skipQueue = false, revit }: { skipQueue?: boolean; revit?: RevitConnection } = {}
): Promise<T> {
  // For requests that must answer while an earlier one is still stuck in Revit.
  if (skipQueue) {
    return connectAndRun(operation, revit);
  }

  // Wait for any pending connection to complete before starting a new one
  const previousMutex = connectionMutex;
  let releaseMutex: () => void;
  connectionMutex = new Promise<void>((resolve) => {
    releaseMutex = resolve;
  });
  await previousMutex;

  try {
    return await connectAndRun(operation, revit);
  } finally {
    // Release the mutex so the next request can proceed
    releaseMutex!();
  }
}

async function connectAndRun<T>(
  operation: (client: RevitClientConnection) => Promise<T>,
  revit?: RevitConnection
): Promise<T> {
  // Looked up on every call: the plugin opens a new pipe each time the user connects.
  const { pipe, token } = revit ?? findRevit();
  const revitClient = new RevitClientConnection(pipe, token);

  try {
    // 连接到Revit客户端
    if (!revitClient.isConnected) {
      await new Promise<void>((resolve, reject) => {
        const cleanup = () => {
          clearTimeout(timer);
          revitClient.socket.removeListener("connect", onConnect);
          revitClient.socket.removeListener("error", onError);
        };

        const onConnect = () => {
          cleanup();
          resolve();
        };

        const onError = () => {
          cleanup();
          reject(new Error(NOT_CONNECTED));
        };

        const timer = setTimeout(onError, 5000);

        revitClient.socket.on("connect", onConnect);
        revitClient.socket.on("error", onError);

        revitClient.connect();
      });
    }

    // 执行操作
    return await operation(revitClient);
  } finally {
    // 断开连接
    revitClient.disconnect();
  }
}
