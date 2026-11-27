using System.IO;
using AlterTools.Utils;
using AlterTools.Utils.Extensions;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using InvalidOperationException = Autodesk.Revit.Exceptions.InvalidOperationException;
using TaskDialog = Autodesk.Revit.UI.TaskDialog;

namespace AlterTools.atLink;

internal static class Helper
{
    private static string DiffCoord => Resources.Strings.DiffCoordError;

    internal static void CreateLinks(this IConfigLink configLink, UIApplication uiApp)
    {
        using Document doc = uiApp.ActiveUIDocument.Document;

        bool isCurrentWorkset = configLink.IsCurrentWorkset;
        bool setWorksetId = !isCurrentWorkset && configLink.Worksets.Length > 0;

        List<Entry> entries =
        [
            .. configLink.Entries
                .Where(entry => !string.IsNullOrWhiteSpace(entry.Name)
                                && File.Exists(entry.Name))
                .OrderBy(entry => entry.SelectedWorkset?.Name ?? string.Empty)
        ];

        LinkProps props = new(doc.GetWorksetTable(),
            setWorksetId,
            configLink.PinLinks,
            configLink.WorksetPrefixes);

        entries.ForEach(entry => TryCreateLink(doc, entry, props));
    }

    private static void TryCreateLink(Document doc, Entry entry, LinkProps props)
    {
        using BasicFileInfo fileInfo = BasicFileInfo.Extract(entry.Name);
        bool centralPathAvailable = File.Exists(entry.Name);

        using ModelPath linkPath = ModelPathUtils.ConvertUserVisiblePathToModelPath(entry.Name);

        using RevitLinkOptions revitLinkOptions = fileInfo.IsWorkshared && 0 != props.WorksetPrefixes.Length
            ? new RevitLinkOptions(false, linkPath.CloseWorksets(null,
                centralPathAvailable,
                props.WorksetPrefixes))
            : new RevitLinkOptions(false);

        using Transaction tr = new(doc);

        tr.Start($"{Resources.Strings.Link} {Path.GetFileNameWithoutExtension(entry.Name)}");

        if (props.SetWorksetId)
        {
            props.WorksetTable.SetActiveWorksetId(entry.SelectedWorkset.Id);
        }

        RevitLinkInstance revitLinkInstance;
        LinkLoadResult linkLoadResult = null;

        using DwgImportDialogSuppressor suppressor = new();

        try
        {
            linkLoadResult = RevitLinkType.Create(doc, linkPath, revitLinkOptions);
            revitLinkInstance = RevitLinkInstance.Create(doc, linkLoadResult.ElementId, entry.SelectedImportPlacement);
            revitLinkInstance.Pinned = props.PinLink;

            tr.Commit();
        }
        catch (InvalidOperationException)
        {
            if (linkLoadResult is null)
            {
                tr.RollBack();
                return;
            }

            revitLinkInstance = RevitLinkInstance.Create(doc, linkLoadResult.ElementId, ImportPlacement.Origin);
            ShowYesNoTaskDialog(DiffCoord, () => doc.AcquireCoordinates(revitLinkInstance.Id));
            revitLinkInstance.Pinned = props.PinLink;

            tr.Commit();
        }
        catch
        {
            tr.RollBack();
        }
    }

    private static void ShowYesNoTaskDialog(string msg, Action action)
    {
        TaskDialogResult result =
            TaskDialog.Show(Resources.Strings.Error,
                msg,
                TaskDialogCommonButtons.Yes | TaskDialogCommonButtons.No);
        if (result is not TaskDialogResult.Yes) return;

        action?.Invoke();
    }
}