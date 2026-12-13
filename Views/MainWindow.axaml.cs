using Avalonia.Controls;
using Avalonia.Interactivity;
using AsterMail.Services;
using AsterMail.ViewModels;

namespace AsterMail.Views;

public partial class MainWindow : Window
{
    private readonly CredentialVault _credentialVault;
    private readonly ImapMailService _imapMailService;
    private readonly MailListViewModel _viewModel;

    public MainWindow()
    {
        InitializeComponent();
        _credentialVault = new CredentialVault();
        _imapMailService = new ImapMailService();
        _viewModel = new MailListViewModel(_credentialVault, _imapMailService);
        DataContext = _viewModel;
        Closed += (_, _) =>
        {
            _credentialVault.Lock();
            _viewModel.ReloadAccounts();
        };
    }

    private async void OpenAddressBook_Click(object? sender, RoutedEventArgs e)
    {
        var window = new AddressBookWindow
        {
            DataContext = new MainViewModel(),
        };
        await window.ShowDialog(this);
    }

    private async void OpenAccountManagement_Click(object? sender, RoutedEventArgs e)
    {
        if (!await EnsureVaultUnlockedAsync())
        {
            return;
        }

        var window = new AccountManagementWindow
        {
            DataContext = new AccountManagementViewModel(_credentialVault, _imapMailService),
        };
        await window.ShowDialog(this);
        _viewModel.ReloadAccounts();
    }

    private async void ToggleVault_Click(object? sender, RoutedEventArgs e)
    {
        if (_credentialVault.IsUnlocked)
        {
            _credentialVault.Lock();
            _viewModel.ReloadAccounts();
            _viewModel.NotifyVaultStateChanged();
            _viewModel.StatusMessage = "パスワード保管庫をロックしました。";
            return;
        }

        await EnsureVaultUnlockedAsync();
        _viewModel.NotifyVaultStateChanged();
    }

    private async Task<bool> EnsureVaultUnlockedAsync()
    {
        if (_credentialVault.IsUnlocked)
        {
            return true;
        }

        var window = new VaultAccessWindow(_credentialVault);
        var unlocked = await window.ShowDialog<bool>(this);
        if (unlocked)
        {
            _viewModel.ReloadAccounts();
            _viewModel.NotifyVaultStateChanged();
            _viewModel.StatusMessage = "パスワード保管庫を解除しました。";
        }

        return unlocked;
    }
}
