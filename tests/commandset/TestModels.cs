using System.IO;
using Autodesk.Revit.ApplicationServices;
using Autodesk.Revit.DB;

namespace RevitMCPCommandSet.Tests;

/// <summary>New models from the templates installed with Revit, in whatever language there is.</summary>
internal static class TestModels
{
    /// <summary>With title blocks, wall types, stairs and so on.</summary>
    public static Document Architecture(Application app) => FromTemplate(app, "Default*.rte");

    /// <summary>With pipe types and their fittings.</summary>
    public static Document Plumbing(Application app) => FromTemplate(app, "Systems-Default*.rte");

    /// <summary>Revit's own templates in German are among the few with legend components.</summary>
    public static Document WithLegends(Application app) => FromTemplate(app, "BIM_Architektur*Vereinfacht.rte");

    private static Document FromTemplate(Application app, string pattern)
    {
        string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            "Autodesk", $"RVT {app.VersionNumber}", "Templates");
        string template = Directory.Exists(root)
            ? Directory.GetFiles(root, pattern, SearchOption.AllDirectories)
                .Where(f => Path.GetDirectoryName(f) != root && !f.Contains("Imperial"))
                .OrderBy(f => f.Contains("Portuguese") ? 0 : f.Contains(@"\English\") ? 1 : 2)
                .FirstOrDefault()
            : null;
        return app.NewProjectDocument(template ?? throw new FileNotFoundException(
            $"These tests need Revit's own project templates ({pattern}) in {root}. Install the Autodesk content."));
    }

    public static List<T> All<T>(Document doc) where T : Element =>
        new FilteredElementCollector(doc).OfClass(typeof(T)).Cast<T>().ToList();

    /// <summary>For preparing a model, not for the change under test.</summary>
    public static T Change<T>(Document doc, Func<T> work)
    {
        using var transaction = new Transaction(doc, "Prepare test");
        FailureHandlingOptions options = transaction.GetFailureHandlingOptions();
        transaction.SetFailureHandlingOptions(options.SetFailuresPreprocessor(new WarningsAccepted()));
        transaction.Start();
        T result = work();
        TransactionStatus status = transaction.Commit();
        return status == TransactionStatus.Committed
            ? result
            : throw new InvalidOperationException($"The test model couldn't be prepared ({status}).");
    }

    private sealed class WarningsAccepted : IFailuresPreprocessor
    {
        public FailureProcessingResult PreprocessFailures(FailuresAccessor failures)
        {
            failures.DeleteAllWarnings();
            return FailureProcessingResult.Continue;
        }
    }
}
