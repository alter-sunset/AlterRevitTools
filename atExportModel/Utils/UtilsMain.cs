using System.IO;
using AlterTools.atExportModel.Configs;
using AlterTools.atExportModel.Enums;
using AlterTools.Utils.Extensions;
using Autodesk.Revit.DB;
using Application = Autodesk.Revit.ApplicationServices.Application;

namespace AlterTools.atExportModel.Utils;

public static class UtilsMain
{
    public static void ProcessModel(Application app, ConfigExportSingle config)
    {
        bool dontOpen = !config.ExportNWC &&
                        !config.ExportIFC &&
                        !config.CleanModel &&
                        !config.ExportDWG &&
                        config.ExportRVT &&
                        config.RvtExportMode == RvtExportMode.Transmit;

        // 1. Check if file should be opened at all -- forgot about RevitServer, maybe need to add external worker?
        if (dontOpen)
        {
            string transFilePath = Path.Combine(config.FolderPathRVT, Path.GetFileName(config.FileName));
            File.Copy(config.FileName, transFilePath, true);

            // TODO: add copying mechanism for RS

            using ModelPath transModelPath = ModelPathUtils.ConvertUserVisiblePathToModelPath(transFilePath);
            transModelPath.UnloadRevitLinks(config.FolderPathRVT);
            return;
        }

        // 2. Open model
        using Document doc = DocumentExtensions.OpenDocument(config.FileName, app, out bool isWorkshared);
        if (doc is null) return;

        string modelName = doc.Title.RemoveDetach();

        // 3. Export NWC
        if (config.ExportNWC)
        {
            // TODO: might need to open all worksets in cases of export with links
            using NavisworksExportOptions options = UtilsNWC.GetNWCExportOptions(config, doc);
            doc.Export(config.FolderPathNWC, modelName, options);
        }

        // 4. Export IFC and rollback transaction
        if (config.ExportIFC)
        {
            using Transaction tr = new(doc);
            tr.Start(Resources.Strings.IFCTitle);

            using IFCExportOptions options = UtilsIFC.GetIFCExportOptions(config, doc);
            doc.Export(config.FolderPathIFC, modelName, options);

            tr.RollBack();
        }

        // 5. Export DWG
        if (config.ExportDWG)
        {
            View3D view = new FilteredElementCollector(doc)
                .OfClass(typeof(View3D))
                .Cast<View3D>()
                .FirstOrDefault(el => el.Name == config.ViewName && !((View3D)el).IsTemplate);

            if (view is null)
                throw new InvalidOperationException($"3D view '{config.ViewName}' was not found in '{doc.Title}'.");

            if (!view.CanBePrinted)
                throw new InvalidOperationException($"3D view '{view.Name}' cannot be exported.");

            using DWGExportOptions options = new();
            options.ExportOfSolids = SolidGeometry.ACIS;
            if (!doc.Export(config.FolderPathDWG, modelName, [view.Id], options))
                throw new InvalidOperationException($"DWG export failed for '{doc.Title}'.");
        }

        // 6. Export RVT
        if (config.ExportRVT)
        {
            // 7. Clean
            if (config.CleanModel)
            {
                UtilsRVT.CleanTheModel(doc, config.ConfigClean);
            }

            string fileDetachedPath = Path.Combine(config.FolderPathRVT, $"{modelName}.rvt");

            using ModelPath modelPath = ModelPathUtils.ConvertUserVisiblePathToModelPath(config.FileName);
            TransmissionData transData = null;
            if (isWorkshared) transData = TransmissionData.ReadTransmissionData(modelPath);

            DocumentExtensions.SaveDocument(doc, fileDetachedPath, isWorkshared, transData);

            UtilsRVT.CleanupAndClose(doc, fileDetachedPath, isWorkshared, config.RvtExportMode);
            return;
        }

        DocumentExtensions.CloseDocument(doc);
    }
}