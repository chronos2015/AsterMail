using System.Collections.ObjectModel;
using System.Net.Sockets;
using System.Text.Json;
using AsterMail.Models;
using AsterMail.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MailKit;
using MailKit.Security;

namespace AsterMail.ViewModels;

public partial class AccountManagementViewModel : ViewModelBase
{
    private readonly CredentialVault _credentialVault;
    private readonly ImapMailService _imapMailService;

    public AccountManagementViewModel(
        CredentialVault credentialVault,
        ImapMailService imapMailService)
    {
        _credentialVault = credentialVault;
        _imapMailService = imapMailService;
        ReloadAccounts();
    }

    public ObservableCollection<MailAccount> Accounts { get; } = [];

    public IReadOnlyList<ImapSecurityChoice> SecurityOptions { get; } =
    [
        new(ImapSecurityOption.SslOnConnect, "SSL/TLS"),
        new(ImapSecurityOption.StartTls, "STARTTLS"),
    ];

    public bool HasSelectedAccount => SelectedAccount is not null;

    [ObservableProperty]
    private MailAccount? selectedAccount;

    [ObservableProperty]
    private string accountName = string.Empty;

    [ObservableProperty]
    private string emailAddress = string.Empty;

    [ObservableProperty]
    private string imapHost = string.Empty;

    [ObservableProperty]
    private int imapPort = 993;

    [ObservableProperty]
    private ImapSecurityOption security = ImapSecurityOption.SslOnConnect;

    [ObservableProperty]
    private ImapSecurityChoice? selectedSecurityChoice;

    [ObservableProperty]
    private string username = string.Empty;

    [ObservableProperty]
    private string password = string.Empty;

    [ObservableProperty]
    private bool isBusy;

    [ObservableProperty]
    private string statusMessage = string.Empty;

    partial void OnSelectedAccountChanged(MailAccount? value)
    {
        OnPropertyChanged(nameof(HasSelectedAccount));
        if (value is null)
        {
            ClearEditor();
            return;
        }

        AccountName = value.Name;
        EmailAddress = value.EmailAddress;
        ImapHost = value.ImapHost;
        ImapPort = value.ImapPort;
        Security = value.Security;
        SelectedSecurityChoice = SecurityOptions.First(choice => choice.Value == value.Security);
        Username = value.Username;
        Password = string.Empty;
        StatusMessage = "既存パスワードを維持する場合は、パスワード欄を空のままにしてください。";
    }

    partial void OnSelectedSecurityChoiceChanged(ImapSecurityChoice? value)
    {
        if (value is not null)
        {
            Security = value.Value;
        }
    }

    [RelayCommand]
    private void AddAccount()
    {
        SelectedAccount = null;
        ClearEditor();
        StatusMessage = "アカウント情報を入力してください。";
    }

    [RelayCommand]
    private void SaveAccount()
    {
        if (!TryCreateAccount(out var account))
        {
            return;
        }

        var isNewAccount = SelectedAccount is null;
        if (isNewAccount && string.IsNullOrEmpty(Password))
        {
            StatusMessage = "新しいアカウントのパスワードを入力してください。";
            return;
        }

        try
        {
            _credentialVault.SaveAccount(account, string.IsNullOrEmpty(Password) ? null : Password);

            ReloadAccounts(account.Id);
            Password = string.Empty;
            StatusMessage = "アカウントを保存しました。パスワードはマスターパスワードで暗号化して保存されています。";
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException)
        {
            StatusMessage = $"アカウントを保存できませんでした: {exception.Message}";
        }
    }

    [RelayCommand]
    private void DeleteAccount()
    {
        if (SelectedAccount is null)
        {
            StatusMessage = "削除するアカウントを選択してください。";
            return;
        }

        var accountId = SelectedAccount.Id;
        try
        {
            _credentialVault.DeleteAccount(accountId);
            ReloadAccounts();
            StatusMessage = "アカウントを削除しました。";
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException)
        {
            StatusMessage = $"アカウントを削除できませんでした: {exception.Message}";
        }
    }

    [RelayCommand]
    private async Task TestConnectionAsync()
    {
        if (!TryCreateAccount(out var account))
        {
            return;
        }

        var connectionPassword = Password;
        if (string.IsNullOrEmpty(connectionPassword) &&
            !_credentialVault.TryGetPassword(account.Id, out connectionPassword!))
        {
            StatusMessage = "接続テスト用のパスワードを入力してください。";
            return;
        }

        IsBusy = true;
        try
        {
            await _imapMailService.TestConnectionAsync(account, connectionPassword);
            StatusMessage = "IMAPサーバーへの接続と認証に成功しました。";
        }
        catch (Exception exception) when (IsImapFailure(exception))
        {
            StatusMessage = $"接続テストに失敗しました: {exception.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private bool TryCreateAccount(out MailAccount account)
    {
        account = SelectedAccount ?? new MailAccount();
        if (string.IsNullOrWhiteSpace(AccountName) ||
            string.IsNullOrWhiteSpace(EmailAddress) ||
            string.IsNullOrWhiteSpace(ImapHost) ||
            string.IsNullOrWhiteSpace(Username))
        {
            StatusMessage = "アカウント名、メールアドレス、IMAPサーバー、ユーザー名を入力してください。";
            return false;
        }

        if (ImapPort is < 1 or > 65535)
        {
            StatusMessage = "ポート番号は1から65535の範囲で入力してください。";
            return false;
        }

        account.Name = AccountName.Trim();
        account.EmailAddress = EmailAddress.Trim();
        account.ImapHost = ImapHost.Trim();
        account.ImapPort = ImapPort;
        account.Security = Security;
        account.Username = Username.Trim();
        return true;
    }

    private void ReloadAccounts(Guid? selectedAccountId = null)
    {
        var targetId = selectedAccountId ?? SelectedAccount?.Id;
        Accounts.Clear();
        foreach (var account in _credentialVault.GetAccounts())
        {
            Accounts.Add(account);
        }

        SelectedAccount = Accounts.FirstOrDefault(account => account.Id == targetId);
    }

    private void ClearEditor()
    {
        AccountName = string.Empty;
        EmailAddress = string.Empty;
        ImapHost = string.Empty;
        ImapPort = 993;
        Security = ImapSecurityOption.SslOnConnect;
        SelectedSecurityChoice = SecurityOptions[0];
        Username = string.Empty;
        Password = string.Empty;
    }

    private static bool IsImapFailure(Exception exception) =>
        exception is CommandException or ProtocolException or AuthenticationException or
            IOException or SocketException or TimeoutException;
}

public sealed record ImapSecurityChoice(ImapSecurityOption Value, string DisplayName);
