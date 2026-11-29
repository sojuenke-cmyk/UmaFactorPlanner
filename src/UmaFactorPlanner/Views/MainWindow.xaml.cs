using System.Windows;
using UmaFactorPlanner.ViewModels;

namespace UmaFactorPlanner.Views;

public partial class MainWindow : Window
{
    public MainWindow(MainViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
    }
}