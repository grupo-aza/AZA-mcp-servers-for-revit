using Autodesk.Revit.UI;
using Newtonsoft.Json.Linq;
using RevitMCPCommandSet.Utils;
using RevitMCPSDK.API.Base;

namespace RevitMCPCommandSet.Commands.ExecuteDynamicCode
{
    /// <summary>
    /// 处理代码执行的命令类
    /// </summary>
    public class ExecuteCodeCommand : RevitCommandBase
    {
        private ExecuteCodeEventHandler _handler => (ExecuteCodeEventHandler)Handler;

        public override string CommandName => "send_code_to_revit";

        protected override ModelAccess GetModelAccess(JObject parameters) =>
            parameters["transactionMode"]?.Value<string>() == ExecuteCodeEventHandler.TransactionModeNone
                ? ModelAccess.ChangesOnItsOwn
                : ModelAccess.Changes;

        public ExecuteCodeCommand(UIApplication uiApp)
            : base(new ExecuteCodeEventHandler(), uiApp)
        {
        }

        public override object Execute(JObject parameters, string requestId)
        {
            try
            {
                // 参数验证
                if (!parameters.ContainsKey("code"))
                {
                    throw new ArgumentException("Missing required parameter: 'code'");
                }

                // 解析代码和参数
                string code = parameters["code"].Value<string>();
                JArray parametersArray = parameters["parameters"] as JArray;
                object[] executionParameters = parametersArray?.ToObject<object[]>() ?? Array.Empty<object>();
                string transactionMode = parameters["transactionMode"]?.Value<string>() ?? ExecuteCodeEventHandler.TransactionModeAuto;

                // 设置执行参数
                _handler.SetExecutionParameters(code, executionParameters, transactionMode);

                // 触发外部事件并等待完成
                if (RaiseAndWaitForCompletion(60000)) // 1分钟超时
                {
                    return _handler.ResultInfo;
                }
                else
                {
                    throw new TimeoutException("O Revit demorou demais para executar o código");
                }
            }
            catch (Exception ex)
            {
                throw new Exception($"{ex.Message}", ex);
            }
        }
    }
}
