using System.Windows;

namespace PreySense.Frontend.Views;

public partial class TuningSettingsWindow : Window
{
    public TuningSettingsWindow()
    {
        InitializeComponent();
        PreySense.Frontend.Services.WindowTransition.PrepareModal(this);
    }

}
