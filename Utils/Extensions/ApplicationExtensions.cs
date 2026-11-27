using Autodesk.Revit.DB;
using Application = Autodesk.Revit.ApplicationServices.Application;

namespace AlterTools.Utils.Extensions;

public static class ApplicationExtensions
{
    public static Document OpenDocument(this Application app, string filePath)
    {
        Document doc = null;

        try
        {
            BasicFileInfo fileInfo = BasicFileInfo.Extract(filePath);
            if (!fileInfo.IsWorkshared)
            {
                doc = app.OpenDocumentFile(filePath);
            }
            else
            {
                ModelPath modelPath = ModelPathUtils.ConvertUserVisiblePathToModelPath(filePath);

                doc = modelPath.OpenDetached(app,
                    new WorksetConfiguration(WorksetConfigurationOption.OpenAllWorksets));
            }
        }
        catch
        {
            // ignored
        }

        return doc;
    }
}