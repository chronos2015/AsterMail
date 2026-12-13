using Avalonia.Controls;
using Avalonia.Interactivity;
using AsterMail.ViewModels;

namespace AsterMail.Views;

public partial class AccountManagementWindow : Window
{
    public AccountManagementWindow()
    {
        InitializeComponent();
    }

    private async void DeleteAccount_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not AccountManagementViewModel viewModel || viewModel.SelectedAccount is null)
        {
            return;
        }

        var confirmation = new Window
        {
            Title = "アカウントの削除",
            Width = 400,
            Height = 160,
            MinWidth = 400,
            MinHeight = 160,
            MaxWidth = 400,
            MaxHeight = 160,
            CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = new StackPanel
            {
                Margin = new Avalonia.Thickness(18),
                Spacing = 16,
                Children =
                {
                    new TextBlock
                    {
                        Text = $"「{viewModel.SelectedAccount.Name}」と保存済みパスワードを削除します。",
                        TextWrapping = Avalonia.Media.TextWrapping.Wrap,
                    },
                    new StackPanel
                    {
                        Orientation = Avalonia.Layout.Orientation.Horizontal,
                        HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right,
                        Spacing = 8,
                        Children =
                        {
                            new Button { Content = "キャンセル", IsCancel = true },
                            new Button { Content = "削除", IsDefault = true },
                        },
                    },
                },
            },
        };

        var buttons = (StackPanel)((StackPanel)confirmation.Content!).Children[1]!;
        ((Button)buttons.Children[0]!).Click += (_, _) => confirmation.Close(false);
        ((Button)buttons.Children[1]!).Click += (_, _) => confirmation.Close(true);
        if (await confirmation.ShowDialog<bool>(this))
        {
            viewModel.DeleteAccountCommand.Execute(null);
        }
    }

    private void Close_Click(object? sender, RoutedEventArgs e) => Close();
}
