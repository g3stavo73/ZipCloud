using Avalonia;
using Avalonia.Controls;

namespace ZipCloud.ConsoleApp.Views;

public partial class OverviewView : UserControl
{
    public OverviewView()
    {
        InitializeComponent();
        SizeChanged += OnSizeChanged;
    }

    private void OnSizeChanged(object? sender, SizeChangedEventArgs e)
    {
        if (StatsPanel is not null)
        {
            StatsPanel.ItemWidth = e.NewSize.Width is > 0 and < 620 ? 140 : 214;
        }
    }
}
