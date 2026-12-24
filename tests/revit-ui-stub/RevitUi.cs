using Autodesk.Revit.ApplicationServices;
using Autodesk.Revit.DB;

namespace Autodesk.Revit.UI;

public class UIApplication
{
    public Application Application => null;
    public UIDocument ActiveUIDocument => null;
}

public class UIDocument
{
    public Document Document => null;
    public View ActiveGraphicalView => null;
}

public interface IExternalEventHandler
{
    void Execute(UIApplication app);
    string GetName();
}
