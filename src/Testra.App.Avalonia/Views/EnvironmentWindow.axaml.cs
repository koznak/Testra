using Avalonia.Controls;
using Avalonia.Interactivity;

namespace Testra.App.Avalonia.Views;

public partial class EnvironmentWindow : Window
{
    public EnvironmentWindow()
    {
        InitializeComponent();
    }

    private void Close_Click(object? sender, RoutedEventArgs e) => Close();
}
