using System;
using Avalonia.Controls;
using JoyPro.Gui.Models;

namespace JoyPro.Gui.Views.Controls;

// A button that opens the game / aircraft tree and closes it after a pick (Models/GameTreeItems.cs GameTreeModel).
public partial class GameTreePicker : UserControl
{
    private GameTreeModel? observed;

    public GameTreePicker()
    {
        InitializeComponent();
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (observed != null)
            observed.PickDone -= Close;
        observed = DataContext as GameTreeModel;
        if (observed != null)
            observed.PickDone += Close;
    }

    private void Close() => PickerButton.Flyout?.Hide();
}
