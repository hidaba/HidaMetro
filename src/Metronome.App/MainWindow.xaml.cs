using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Metronome.App.ViewModels;

namespace Metronome.App;

public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel;

    public MainWindow()
    {
        InitializeComponent();
        Title = $"METRONOME \u2014 ver. {AppInfo.Version}";
        _viewModel = new MainViewModel();
        DataContext = _viewModel;
        Closed += (_, _) => _viewModel.Shutdown();
    }

    /// <summary>
    /// Global shortcuts: Space = Start/Stop (unless a text box or a button has focus),
    /// Up/Down = BPM +-1, Shift+Up/Down = +-5 (unless another control is being edited).
    /// </summary>
    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);

        var focused = FocusManager.GetFocusedElement(this) as DependencyObject;
        bool inTextBox = focused is TextBox || HasAncestor<TextBox>(focused);
        bool onButton = focused is ButtonBase;
        bool onInteractive = focused is Slider or ComboBox or ListBox or TextBox;

        if (e.Key == Key.Space && !inTextBox && !onButton)
        {
            _viewModel.TogglePlayCommand.Execute(null);
            e.Handled = true;
            return;
        }

        if ((e.Key == Key.Up || e.Key == Key.Down) && !inTextBox && !onInteractive)
        {
            int step = (Keyboard.Modifiers & ModifierKeys.Shift) != 0 ? 5 : 1;
            _viewModel.AdjustBpmFromKeyboard(e.Key == Key.Up ? step : -step);
            e.Handled = true;
        }
    }

    private void BpmTextBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            // The binding commits on every keystroke; Enter just confirms and leaves the field.
            _viewModel.RevertBpmText();
            BpmTextBox.MoveFocus(new TraversalRequest(FocusNavigationDirection.Next));
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            _viewModel.RevertBpmText();
            e.Handled = true;
        }
    }

    private void BpmTextBox_LostFocus(object sender, RoutedEventArgs e)
        => _viewModel.RevertBpmText();

    private static bool HasAncestor<T>(DependencyObject? node) where T : DependencyObject
    {
        while (node is not null)
        {
            if (node is T) return true;
            node = node is Visual or System.Windows.Media.Media3D.Visual3D
                ? VisualTreeHelper.GetParent(node)
                : LogicalTreeHelper.GetParent(node);
        }
        return false;
    }
}
