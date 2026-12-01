using JoyPro.Gui.Models;

namespace JoyPro.Gui.ViewModels;

// The aircraft ticks of the import, the DCS refresh and the Layout page as trees (Models/SelectableTagTree.cs): each
// aircraft once with its seats below it, the AI menu ticked with its aircraft. The lists (ImportPlaneOptions ...) stay
// what the commands read.
public sealed partial class MainWindowViewModel
{
    private SelectableTagTree? importPlaneTree;
    private SelectableTagTree? dcsRefreshPlaneTree;
    private SelectableTagTree? layoutPlaneTree;

    public GameTreeModel ImportPlaneTree => (importPlaneTree ??= new SelectableTagTree(ImportPlaneOptions, null, T("Search, e.g. F-16, Mi-24"))).Model;

    public GameTreeModel DcsRefreshPlaneTree => (dcsRefreshPlaneTree ??= new SelectableTagTree(DcsRefreshPlaneOptions, null, T("Search, e.g. F-16, Mi-24"))).Model;

    public GameTreeModel LayoutPlaneTree => (layoutPlaneTree ??= new SelectableTagTree(LayoutPlaneOptions, null, T("Search, e.g. F-16, Mi-24"))).Model;
}
