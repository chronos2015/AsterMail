using System.Collections.ObjectModel;
using System.Net.Sockets;
using AsterMail.Models;
using AsterMail.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MailKit;
using MailKit.Security;
using MailFolder = AsterMail.Models.MailFolder;

namespace AsterMail.ViewModels;

public partial class MailListViewModel : ViewModelBase
{
    private readonly CredentialVault _credentialVault;
    private readonly ImapMailService _imapMailService;

    public MailListViewModel(
        CredentialVault credentialVault,
        ImapMailService imapMailService)
    {
        _credentialVault = credentialVault;
        _imapMailService = imapMailService;
        ReloadAccounts();
        StatusMessage = GetInitialStatus();
    }

    public ObservableCollection<MailAccount> Accounts { get; } = [];

    public ObservableCollection<MailFolder> Folders { get; } = [];

    public ObservableCollection<MailMessageSummary> Messages { get; } = [];

    public string VaultButtonText => _credentialVault.IsUnlocked ? "保管庫をロック" : "保管庫を解除";

    [ObservableProperty]
    private MailAccount? selectedAccount;

    [ObservableProperty]
    private MailFolder? selectedFolder;

    [ObservableProperty]
    private bool isBusy;

    [ObservableProperty]
    private string statusMessage = string.Empty;

    partial void OnSelectedAccountChanged(MailAccount? value)
    {
        SelectedFolder = null;
        Folders.Clear();
        Messages.Clear();
    }

    public void ReloadAccounts(Guid? selectedAccountId = null)
    {
        if (!_credentialVault.IsUnlocked)
        {
            Accounts.Clear();
            Folders.Clear();
            Messages.Clear();
            SelectedAccount = null;
            SelectedFolder = null;
            return;
        }

        var targetAccountId = selectedAccountId ?? SelectedAccount?.Id;
        Accounts.Clear();
        foreach (var account in _credentialVault.GetAccounts())
        {
            Accounts.Add(account);
        }

        SelectedAccount = Accounts.FirstOrDefault(account => account.Id == targetAccountId)
                         ?? Accounts.FirstOrDefault();
    }

    public void NotifyVaultStateChanged() => OnPropertyChanged(nameof(VaultButtonText));

    private string GetInitialStatus() =>
        !_credentialVault.IsUnlocked
            ? "メールを表示するには「保管庫を解除」を選択してください。"
            : Accounts.Count == 0
                ? "「アカウント設定」からIMAPアカウントを追加してください。"
                : "メールフォルダーを選択して更新してください。";
    [RelayCommand]
    private async Task RefreshFoldersAsync()
    {
        if (!TryGetConnection(out var account, out var password))
        {
            return;
        }

        IsBusy = true;
        try
        {
            var accountId = account.Id;
            var selectedFolderFullName = SelectedFolder?.FullName;
            var folders = await _imapMailService.GetFoldersAsync(account, password);
            if (SelectedAccount?.Id != accountId)
            {
                return;
            }

            Folders.Clear();
            foreach (var folder in folders)
            {
                Folders.Add(folder);
            }

            SelectedFolder = Folders.FirstOrDefault(folder => folder.FullName == selectedFolderFullName)
                             ?? Folders.FirstOrDefault(folder =>
                                 string.Equals(folder.Name, "INBOX", StringComparison.OrdinalIgnoreCase))
                             ?? Folders.FirstOrDefault();
            StatusMessage = $"フォルダーを{Folders.Count}件取得しました。";
        }
        catch (Exception exception) when (IsImapFailure(exception))
        {
            StatusMessage = $"フォルダーを取得できませんでした: {exception.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task RefreshMessagesAsync()
    {
        if (!TryGetConnection(out var account, out var password))
        {
            return;
        }

        if (SelectedFolder is null)
        {
            StatusMessage = "メールフォルダーを選択してください。";
            return;
        }

        IsBusy = true;
        try
        {
            var accountId = account.Id;
            var folderFullName = SelectedFolder.FullName;
            var messages = await _imapMailService.GetMessagesAsync(account, password, folderFullName);
            if (SelectedAccount?.Id != accountId || SelectedFolder?.FullName != folderFullName)
            {
                return;
            }

            Messages.Clear();
            foreach (var message in messages)
            {
                Messages.Add(message);
            }

            StatusMessage = $"サーバーからメール一覧を{Messages.Count}件取得しました。本文や添付ファイルは保存していません。";
        }
        catch (Exception exception) when (IsImapFailure(exception))
        {
            StatusMessage = $"メール一覧を取得できませんでした: {exception.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private bool TryGetConnection(out MailAccount account, out string password)
    {
        account = SelectedAccount!;
        password = string.Empty;
        if (SelectedAccount is null)
        {
            StatusMessage = "IMAPアカウントを追加してください。";
            return false;
        }

        if (!_credentialVault.IsUnlocked)
        {
            StatusMessage = "「保管庫を解除」してからメールを更新してください。";
            return false;
        }

        if (!_credentialVault.TryGetPassword(SelectedAccount.Id, out password))
        {
            StatusMessage = "このアカウントのパスワードが保管庫にありません。アカウント設定から登録してください。";
            return false;
        }

        return true;
    }

    private static bool IsImapFailure(Exception exception) =>
        exception is CommandException or ProtocolException or AuthenticationException or
            IOException or SocketException or TimeoutException;
}
