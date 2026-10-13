using System.IO;
using AlterTools.Utils;
using AlterTools.Utils.Extensions;
using AlterTools.Utils.Logger;
using Autodesk.Revit.DB;
using Application = Autodesk.Revit.ApplicationServices.Application;
using View = Autodesk.Revit.DB.View;

namespace AlterTools.atParams;

public class Helper(string file, Application app, IConfigParams config, CsvHelper csvHelper, ILogger logger)
{
    private string FileName => Path.GetFileName(file);
    private readonly string[] _parametersNames = config.ParametersNames;
    private readonly string _viewName = config.ViewName;

    public void ExportParameters()
    {
        DateTime startTime = DateTime.Now;
        logger.Start(FileName);

        if (!File.Exists(file))
        {
            logger.Error(string.Format(Resources.Strings.FileNotFound, FileName));
            return;
        }

        try
        {
            using Document doc = app.OpenDocument(file, out _);
            if (doc is null)
            {
                logger.Error(string.Format(Resources.Strings.CantOpenDoc, FileName));
                return;
            }

            logger.FileOpened();

            View targetView = new FilteredElementCollector(doc)
                .OfClass(typeof(View))
                .Cast<View>()
                .FirstOrDefault(v =>
                    !v.IsTemplate &&
                    v.Name.Equals(_viewName, StringComparison.OrdinalIgnoreCase));
            if (targetView is null)
            {
                logger.Error(string.Format(Resources.Strings.CantFindView, _viewName));
                return;
            }

            using ElementCategoryFilter filterOutHvac = new(BuiltInCategory.OST_HVAC_Zones, true);

            IEnumerable<ParametersTable> paramTables = new FilteredElementCollector(doc, targetView.Id)
                .WhereElementIsNotElementType()
                .WherePasses(filterOutHvac)
                .Where(el => el.IsPhysicalElement())
                .Where(el => !string.IsNullOrWhiteSpace(
                    el.get_Parameter(BuiltInParameter.ELEM_FAMILY_AND_TYPE_PARAM)
                        .GetValueString()))
                .Select(GetParametersTable);

            foreach (ParametersTable table in paramTables)
            {
                csvHelper.WriteElement(table);
            }

            csvHelper.Flush();

            doc.Close(false);

            logger.Success(Resources.Strings.ExportFinished);
            logger.TimeForFile(startTime);
        }
        catch (Exception ex)
        {
            logger.Error(string.Format(Resources.Strings.ErrorOnFile, FileName, ex.Message));
        }

        logger.LineBreak();
    }

    private static Dictionary<string, string> GetParametersSet(Element el, string[] paramsNames) =>
        paramsNames.ToDictionary(pN => pN, pN => GetParameterString(el, pN));


    private static Parameter FindParameter(Element element, string parameterName)
    {
        Parameter param = element.LookupParameter(parameterName);
        if (param is not null && param.HasValue) return param;

        ElementId typeId = element.GetTypeId();
        if (typeId == ElementId.InvalidElementId) return null;

        param = element.Document.GetElement(typeId)?.LookupParameter(parameterName);
        return param is not null && param.HasValue
            ? param
            : null;
    }

    private static string GetParameterString(Element element, string parameterName)
    {
        Parameter param = FindParameter(element, parameterName);
        return param == null
            ? string.Empty
            : param.GetValueString();
    }

    private ParametersTable GetParametersTable(Element el)
    {
        return new ParametersTable
        {
            ModelName = FileName,
            Parameters = GetParametersSet(el, _parametersNames),
#if R24_OR_GREATER
            ElementId = el.Id.Value,
#else
            ElementId = el.Id.IntegerValue,
#endif
        };
    }
}