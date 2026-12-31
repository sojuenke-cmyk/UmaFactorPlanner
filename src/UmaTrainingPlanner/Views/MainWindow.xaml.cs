using System.Windows;
using UmaTrainingPlanner.ViewModels;

namespace UmaTrainingPlanner.Views;

public partial class MainWindow : Window
{
    public MainWindow(MainViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
    }
}