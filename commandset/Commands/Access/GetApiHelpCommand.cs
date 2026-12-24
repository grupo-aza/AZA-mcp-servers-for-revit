using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using Newtonsoft.Json.Linq;
using RevitMCPCommandSet.Utils;
using RevitMCPSDK.API.Interfaces;

namespace RevitMCPCommandSet.Commands.Access
{
    /// <summary>
    /// Looks up types and members of the running Revit's API. It only reads the loaded assemblies, so it doesn't
    /// need Revit's thread and answers even while Revit is busy.
    /// </summary>
    public class GetApiHelpCommand : IRevitCommand
    {
        private static readonly Lazy<ApiLookup> Lookup = new Lazy<ApiLookup>(
            () => new ApiLookup(new[] { typeof(Document).Assembly, typeof(UIApplication).Assembly }));

        private readonly string _revitVersion;

        public string CommandName => "get_api_help";

        public GetApiHelpCommand(UIApplication uiApp)
        {
            _revitVersion = uiApp.Application.VersionNumber;
        }

        public object Execute(JObject parameters, string requestId)
        {
            int maxMembers = Math.Min(Math.Max(parameters?["maxMembers"]?.Value<int?>() ?? 80, 1), 300);
            ApiLookup.Result result = Lookup.Value.Find(
                parameters?["query"]?.Value<string>(),
                parameters?["filter"]?.Value<string>(),
                maxMembers);

            return new
            {
                revitVersion = _revitVersion,
                found = result.Found,
                message = result.Message,
                types = result.Types,
                suggestions = result.Suggestions
            };
        }
    }
}
