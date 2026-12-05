using System.Windows;
using System.Windows.Media;

namespace DutyReminder.App.Views;

/// <summary>触摸友好的消息 / 确认 / 输入对话框。</summary>
public partial class MessageDialog : Window
{
    public MessageDialog(string title, string message, string okText, string? cancelText, bool showInput,
        string? initialInput, bool danger)
    {
        InitializeComponent();
        TitleText.Text = title;
        MessageText.Text = message;

        if (danger)
        {
            OkButton.Style = (Style)FindResource("DangerButton");
            TitleText.Foreground = new SolidColorBrush(Color.FromRgb(0xB9, 0x1C, 0x1C));
        }

        OkButton.Content = okText;
        if (cancelText is null)
        {
            CancelButton.Visibility = Visibility.Collapsed;
        }
        else
        {
            CancelButton.Content = cancelText;
        }

        if (showInput)
        {
            InputBox.Visibility = Visibility.Visible;
            InputBox.Text = initialInput ?? string.Empty;
            Loaded += (_, _) =>
            {
                InputBox.Focus();
                InputBox.SelectAll();
            };
        }

        Loaded += (_, _) =>
        {
            if (!showInput)
            {
                OkButton.Focus();
            }
        };
    }

    public string InputText => InputBox.Text;

    private void OnOkClick(object sender, RoutedEventArgs e)
    {
        DialogResult = true;
        Close();
    }

    private void OnCancelClick(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
