using Autodesk.Revit.DB;

namespace RevitMCPCommandSet.Services.Parameters
{
    internal static class ParameterUnits
    {
        /// <summary>Takes a plain number to be in the unit the project displays for this parameter.</summary>
        /// <param name="unit">That unit's name, or null for numbers without one.</param>
        public static double ToInternal(Parameter parameter, double value, out string unit)
        {
#if REVIT2022_OR_GREATER
            ForgeTypeId displayed;
#else
            DisplayUnitType displayed;
#endif
            try
            {
#if REVIT2022_OR_GREATER
                displayed = parameter.GetUnitTypeId();
#else
                displayed = parameter.DisplayUnitType;
#endif
            }
            catch (Autodesk.Revit.Exceptions.InvalidOperationException)
            {
                // Plain numbers have no unit.
                unit = null;
                return value;
            }

            unit = LabelUtils
#if REVIT2022_OR_GREATER
                .GetLabelForUnit(displayed);
#else
                .GetLabelFor(displayed);
#endif
            return UnitUtils.ConvertToInternalUnits(value, displayed);
        }
    }
}
