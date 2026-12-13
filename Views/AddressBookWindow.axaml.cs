using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using AsterMail.ViewModels;

namespace AsterMail.Views;

public partial class AddressBookWindow : Window
{
    private static readonly FilePickerFileType VCardFileType = new("vCard files")
    {
        Patterns = ["*.vcf"],
    };

    public AddressBookWindow()
    {
        InitializeComponent();
    }

    private async void ChangeRootFolder_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel viewModel)
        {
            return;
        }

        var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "アドレス帳の保存先を選択",
            AllowMultiple = false,
        });

        if (folders.Count == 0)
        {
            return;
        }

        if (!folders[0].Path.IsFile)
        {
            viewModel.StatusMessage = "この保存先はローカルフォルダーではありません。";
            return;
        }

        viewModel.SetRootPath(folders[0].Path.LocalPath);
    }

    private async void ImportContacts_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel viewModel)
        {
            return;
        }

        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "インポートするVCFファイルを選択",
            AllowMultiple = true,
            FileTypeFilter = [VCardFileType],
        });

        if (files.Count == 0)
        {
            return;
        }

        if (files.Any(file => !file.Path.IsFile))
        {
            viewModel.StatusMessage = "ローカルに保存されたVCFファイルを選択してください。";
            return;
        }

        viewModel.ImportFiles(files.Select(file => file.Path.LocalPath));
    }

    private async void ExportContact_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel viewModel || viewModel.SelectedContact is null)
        {
            if (DataContext is MainViewModel currentViewModel)
            {
                currentViewModel.StatusMessage = "エクスポートする連絡先を選択してください。";
            }

            return;
        }

        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "VCFファイルにエクスポート",
            SuggestedFileName = $"{GetSafeFileName(viewModel.SelectedContact.DisplayName)}.vcf",
            DefaultExtension = "vcf",
            FileTypeChoices = [VCardFileType],
        });

        if (file is null)
        {
            return;
        }

        if (!file.Path.IsFile)
        {
            viewModel.StatusMessage = "VCFファイルはローカルに保存してください。";
            return;
        }

        viewModel.ExportSelectedContact(file.Path.LocalPath);
    }

    private async void DeleteContact_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel viewModel || viewModel.SelectedContact is null)
        {
            return;
        }

        var confirmed = await ConfirmAsync(
            "連絡先の削除",
            $"「{viewModel.SelectedContact.DisplayName}」を削除します。この操作は元に戻せません。");
        if (confirmed)
        {
            viewModel.DeleteSelectedContact();
        }
    }

    private async Task<bool> ConfirmAsync(string title, string message)
    {
        var dialog = new Window
        {
            Title = title,
            Width = 420,
            Height = 170,
            MinWidth = 420,
            MinHeight = 170,
            MaxWidth = 420,
            MaxHeight = 170,
            CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = new StackPanel
            {
                Margin = new Avalonia.Thickness(20),
                Spacing = 18,
                Children =
                {
                    new TextBlock { Text = message, TextWrapping = Avalonia.Media.TextWrapping.Wrap },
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

        var buttons = (StackPanel)((StackPanel)dialog.Content!).Children[1]!;
        ((Button)buttons.Children[0]!).Click += (_, _) => dialog.Close(false);
        ((Button)buttons.Children[1]!).Click += (_, _) => dialog.Close(true);
        return await dialog.ShowDialog<bool>(this);
    }

    private static string GetSafeFileName(string name)
    {
        var invalidCharacters = Path.GetInvalidFileNameChars();
        var safeName = new string(name.Where(character => !invalidCharacters.Contains(character)).ToArray());
        return string.IsNullOrWhiteSpace(safeName) ? "contact" : safeName;
    }
}
