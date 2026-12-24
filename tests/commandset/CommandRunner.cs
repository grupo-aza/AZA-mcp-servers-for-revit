using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using System.Runtime.Loader;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Events;
using Newtonsoft.Json.Linq;
using RevitMCPCommandSet.Commands;

namespace RevitMCPCommandSet.Tests;

/// <summary>
/// Runs AZAMCP's own commands on a test model, from the JSON the server sends to the JSON it gets back.
/// Only the connection and the wait for Revit's thread are left out, because they need Revit's window.
/// </summary>
internal static class CommandRunner
{
    /// <summary>
    /// The real RevitAPIUI.dll only loads together with Revit's window, so a stub takes its place. It is loaded here,
    /// when the first command runs, because Revit doesn't start if the stub is there before it.
    /// </summary>
    static CommandRunner() =>
        AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(AppContext.BaseDirectory, "ui-stub", "RevitAPIUI.dll"));

    /// <summary>Like the plugin, leaves nothing behind when the command fails.</summary>
    public static JObject Run<TCommand>(Document doc, object request) where TCommand : RevitCommandBase
    {
        // The constructor registers an external event, which only exists while Revit's window does.
        object command = RuntimeHelpers.GetUninitializedObject(typeof(TCommand));
        MethodInfo run = Base(typeof(TCommand)).GetMethod("RunOn", BindingFlags.Instance | BindingFlags.NonPublic);

        using var group = new TransactionGroup(doc, "Test");
        group.Start();
        doc.Application.FailuresProcessing += AcceptWarnings;
        try
        {
            object result = run!.Invoke(command, [doc, JObject.FromObject(request).ToObject(RequestOf(typeof(TCommand)))]);
            group.Assimilate();
            return (JObject)result;
        }
        catch (TargetInvocationException ex) when (ex.InnerException != null)
        {
            group.RollBack();
            ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
            throw;
        }
        finally
        {
            doc.Application.FailuresProcessing -= AcceptWarnings;
        }
    }

    /// <summary>What the command answers when it refuses the request. Fails the test when it accepts it.</summary>
    public static string Refusal<TCommand>(Document doc, object request) where TCommand : RevitCommandBase
    {
        try
        {
            JObject result = Run<TCommand>(doc, request);
            throw new InvalidOperationException($"{typeof(TCommand).Name} accepted a request it should refuse: {result}");
        }
        catch (ArgumentException ex)
        {
            return ex.Message;
        }
        catch (InvalidOperationException ex) when (!ex.Message.Contains("accepted a request"))
        {
            return ex.Message;
        }
    }

    public static ElementId Id(this JToken token) => new(token.Value<long>());

    private static Type RequestOf(Type command) => Base(command).GetGenericArguments()[0];

    private static Type Base(Type type)
    {
        while (!type.IsGenericType || type.GetGenericTypeDefinition() != typeof(ModelCommand<>))
        {
            type = type.BaseType ?? throw new InvalidOperationException("Only commands built on ModelCommand can run here.");
        }

        return type;
    }

    private static void AcceptWarnings(object sender, FailuresProcessingEventArgs e)
    {
        FailuresAccessor failures = e.GetFailuresAccessor();
        if (failures.GetFailureMessages().Any(f => f.GetSeverity() != FailureSeverity.Warning))
        {
            e.SetProcessingResult(FailureProcessingResult.ProceedWithRollBack);
            return;
        }

        failures.DeleteAllWarnings();
    }
}
