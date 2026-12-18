using System.Windows;
using System.Windows.Input;

namespace LegacyIpadCharge.Gui;

public partial class ClosePrompt : Window
{
    internal CloseAction Choice { get; private set; } = CloseAction.Ask;

    internal ClosePrompt() => InitializeComponent();

    private void Choose(object sender, RoutedEventArgs e)
    {
        Choice = sender == KeepButton ? CloseAction.Tray : CloseAction.Exit;
        Close();
    }

    private void PromptKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
            Close();
    }
}
