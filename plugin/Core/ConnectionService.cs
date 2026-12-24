using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Autodesk.Revit.UI;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using RevitMCPSDK.API.Models.JsonRPC;
using RevitMCPSDK.API.Interfaces;
using revit_mcp_plugin.Configuration;
using revit_mcp_plugin.Utils;

namespace revit_mcp_plugin.Core
{
    /// <summary>Loads the enabled commands and runs the ones the MCP server asks for.</summary>
    public class ConnectionService
    {
        // Far larger than any real request; it only stops a misbehaving client from exhausting memory.
        private const int MaxMessageLength = 16 * 1024 * 1024;

        // JSON-RPC reserves -32000 to -32099 for server-defined errors.
        private const int UnauthorizedErrorCode = -32001;
        private const string DryRunPrefix = "dry_run:";

        private static ConnectionService _instance;
        private volatile PipeListener _listener;
        private string _token;
        private UIApplication _uiApp;
        private RevitCommandRegistry _commandRegistry;
        private ILogger _logger;
        private CommandExecutor _commandExecutor;

        public static ConnectionService Instance
        {
            get
            {
                if(_instance == null)
                    _instance = new ConnectionService();
                return _instance;
            }
        }

        private ConnectionService()
        {
            _logger = new Logger();
        }

        public bool IsRunning => _listener != null;

        /// <summary>Commands the AI can call, loaded by Initialize.</summary>
        public int CommandCount => _commandRegistry?.GetRegisteredCommands().Count() ?? 0;

        // 初始化
        // Initialization.
        public void Initialize(UIApplication uiApp)
        {
            _uiApp = uiApp;

            // Start empty: a command that was disabled since the last run must not stay callable.
            _commandRegistry = new RevitCommandRegistry();

            // 初始化事件管理器
            // Initialize ExternalEventManager
            ExternalEventManager.Instance.Initialize(uiApp, _logger);

            // 记录当前 Revit 版本
            // Get the current Revit version.
            var versionAdapter = new RevitMCPSDK.API.Utils.RevitVersionAdapter(_uiApp.Application);
            string currentVersion = versionAdapter.GetRevitVersion();
            _logger.Info("当前 Revit 版本: {0}\nCurrent Revit version: {0}", currentVersion);



            // 创建命令执行器
            // Create CommandExecutor
            _commandExecutor = new CommandExecutor(_commandRegistry, _logger);

            // 加载配置并注册命令
            // Load configuration and register commands.
            ConfigurationManager configManager = new ConfigurationManager(_logger);
            configManager.LoadConfiguration();

            // 加载命令
            // Load command.
            CommandManager commandManager = new CommandManager(
                _commandRegistry, _logger, configManager, _uiApp);
            commandManager.LoadCommands();

            _logger.Info("Connection service initialized");
        }

        public void Start()
        {
            if (IsRunning) return;

            // A fresh name and token per session. The name also keeps two open Revits apart.
            _token = GenerateToken();
            var listener = new PipeListener($"azamcp-{Guid.NewGuid():N}", HandleClient);
            listener.Start();
            _listener = listener;
            try
            {
                ConnectionFile.Write(_uiApp.Application.VersionNumber, listener.Address, _token);
            }
            catch
            {
                // Without the file no client can find this Revit, so let the ribbon button report the failure.
                Stop();
                throw;
            }
        }

        public void Stop()
        {
            if (!IsRunning) return;

            ConnectionFile.Delete();
            _listener.Stop();
            _listener = null;
            _token = null;
        }

        private void HandleClient(Stream stream)
        {
            byte[] buffer = new byte[8192];
            var framer = new MessageFramer(MaxMessageLength);
            int bytesRead;
            while (IsRunning && (bytesRead = stream.Read(buffer, 0, buffer.Length)) > 0)
            {
                List<string> messages;
                try
                {
                    messages = framer.Append(buffer, bytesRead);
                }
                catch (InvalidDataException ex)
                {
                    WriteResponse(stream, CreateErrorResponse(null, JsonRPCErrorCodes.InvalidRequest, ex.Message));
                    return;
                }

                foreach (string message in messages)
                {
                    // Log the size only: the message carries the session token.
                    System.Diagnostics.Trace.WriteLine($"收到消息: {message.Length}\nReceived message: {message.Length} characters");

                    WriteResponse(stream, ProcessJsonRPCRequest(message, out bool closeConnection));
                    if (closeConnection)
                    {
                        return;
                    }
                }
            }
        }

        private string ProcessJsonRPCRequest(string requestJson, out bool closeConnection)
        {
            closeConnection = false;
            JsonRPCRequest request;

            try
            {
                // 解析JSON-RPC请求
                // Parse JSON-RPC requests.
                JObject requestObject = JObject.Parse(requestJson);

                // "auth" isn't part of JSON-RPC, so it's checked here before the request is handed to a command.
                if (!IsAuthorized((requestObject["auth"] as JValue)?.Value as string))
                {
                    _logger.Warning("Rejected a request without a valid session token.");
                    closeConnection = true;
                    return CreateErrorResponse(
                        (requestObject["id"] as JValue)?.Value?.ToString(),
                        UnauthorizedErrorCode,
                        "Unauthorized: the request did not include this Revit session's token. " +
                        "Use the MCP server from the same version as this plugin (see the README); it reads the token from " +
                        ConnectionFile.Folder + "."
                    );
                }

                request = requestObject.ToObject<JsonRPCRequest>();

                // 验证请求格式是否有效
                // Verify that the request format is valid.
                if (request == null || !request.IsValid())
                {
                    return CreateErrorResponse(
                        null,
                        JsonRPCErrorCodes.InvalidRequest,
                        "Invalid JSON-RPC request"
                    );
                }

                // A rehearsal comes under its own method name, so a plugin that doesn't know about rehearsals
                // refuses it instead of ignoring the option and changing the model.
                bool dryRun = request.Method.StartsWith(DryRunPrefix, StringComparison.Ordinal);
                string commandName = dryRun ? request.Method.Substring(DryRunPrefix.Length) : request.Method;

                // 查找命令
                // Search for the command in the registry.
                if (!_commandRegistry.TryGetCommand(commandName, out var command))
                {
                    return CreateErrorResponse(request.Id, JsonRPCErrorCodes.MethodNotFound,
                        $"Revit has no active command named '{commandName}'. If it's new in this version, ask the user to turn it on " +
                        "in Revit: Add-Ins (Complementos) tab, AZAMCP panel, Configurações.");
                }

                JObject parameters = request.GetParamsObject() ?? new JObject();
                if (dryRun)
                {
                    // Command sets are separate DLLs that share only the SDK, so look the property up by name.
                    if (!(command.GetType().GetProperty("SupportsDryRun")?.GetValue(command) is true))
                    {
                        return CreateErrorResponse(request.Id, JsonRPCErrorCodes.InvalidRequest,
                            $"'{commandName}' can't be rehearsed, so nothing was run. Call it without dryRun.");
                    }

                    parameters["dryRun"] = true;
                }

                // 执行命令
                // Execute command.
                try
                {                
                    object result = command.Execute(parameters, request.Id);

                    return CreateSuccessResponse(request.Id, result);
                }
                catch (Exception ex)
                {
                    return CreateErrorResponse(request.Id, JsonRPCErrorCodes.InternalError, ex.Message);
                }
            }
            catch (JsonException)
            {
                // JSON解析错误
                // JSON parsing error.

                closeConnection = true;
                return CreateErrorResponse(
                    null,
                    JsonRPCErrorCodes.ParseError,
                    "Invalid JSON"
                );
            }
            catch (Exception ex)
            {
                // 处理请求时的其他错误
                // Catch other errors produced when processing requests.
                return CreateErrorResponse(
                    null,
                    JsonRPCErrorCodes.InternalError,
                    $"Internal error: {ex.Message}"
                );
            }
        }

        private string CreateSuccessResponse(string id, object result)
        {
            var response = new JsonRPCSuccessResponse
            {
                Id = id,
                Result = result is JToken jToken ? jToken : JToken.FromObject(result)
            };

            return response.ToJson();
        }

        private string CreateErrorResponse(string id, int code, string message, object data = null)
        {
            var response = new JsonRPCErrorResponse
            {
                Id = id,
                Error = new JsonRPCError
                {
                    Code = code,
                    Message = message,
                    Data = data != null ? JToken.FromObject(data) : null
                }
            };

            return response.ToJson();
        }

        private bool IsAuthorized(string token)
        {
            string expected = _token;
            if (token == null || expected == null || token.Length != expected.Length)
            {
                return false;
            }

            // Compare every character so response timing doesn't reveal how much of the token matched.
            int difference = 0;
            for (int i = 0; i < token.Length; i++)
            {
                difference |= token[i] ^ expected[i];
            }
            return difference == 0;
        }

        private static string GenerateToken()
        {
            byte[] bytes = new byte[32];
            using (var rng = RandomNumberGenerator.Create())
            {
                rng.GetBytes(bytes);
            }
            return BitConverter.ToString(bytes).Replace("-", "");
        }

        private static void WriteResponse(Stream stream, string response)
        {
            // The SDK emits compact JSON today, but its version floats. JSON escapes line breaks inside strings,
            // so any raw line break is formatting and can be dropped to keep the response on one line.
            string line = response.Replace("\r", "").Replace("\n", "") + "\n";
            byte[] responseData = Encoding.UTF8.GetBytes(line);
            stream.Write(responseData, 0, responseData.Length);
        }
    }
}
