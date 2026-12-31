using Avalonia;
using Avalonia.Controls;

namespace JoyPro.Gui.Views.Controls;

// The filter bar of the Relations and Binds pages (ViewModels/ListFilterViewModel.cs).
public partial class ListFilterBar : UserControl
{
    // False: only groups and games with their aircraft (the keyboard view: one device, bound keys and free ones).
    public static readonly StyledProperty<bool> ShowsAllProperty = AvaloniaProperty.Register<ListFilterBar, bool>(nameof(ShowsAll), true);

    public bool ShowsAll
    {
        get => GetValue(ShowsAllProperty);
        set => SetValue(ShowsAllProperty, value);
    }

    public ListFilterBar()
    {
        InitializeComponent();
    }
}
