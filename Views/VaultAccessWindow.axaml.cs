using System.Security.Cryptography;
using Avalonia.Controls;
using Avalonia.Interactivity;
using AsterMail.Services;

namespace AsterMail.Views;

public partial class VaultAccessWindow : Window
{
    private readonly CredentialVault _credentialVault;
    private readonly bool _createVault;

    public VaultAccessWindow() : this(new CredentialVault())
    {
    }

    public VaultAccessWindow(CredentialVault credentialVault)
    {
        InitializeComponent();
        _credentialVault = credentialVault;
        _createVault = !credentialVault.IsInitialized;
        Title = _createVault ? "パスワード保管庫の作成" : "パスワード保管庫の解除";
        DescriptionText.Text = _createVault
            ? "アカウントのパスワードを暗号化する保管庫を作成します。12文字以上のマスターパスワードを設定してください。忘れると保存済みパスワードは復元できません。"
            : "設定したマスターパスワードを入力して保管庫を解除してください。";
        ConfirmationPanel.IsVisible = _createVault;
        SubmitButton.Content = _createVault ? "作成" : "解除";
    }

    private async void Submit_Click(object? sender, RoutedEventArgs e)
    {
        var password = MasterPasswordBox.Text ?? string.Empty;
        if (_createVault && password != (ConfirmPasswordBox.Text ?? string.Empty))
        {
            StatusText.Text = "入力したパスワードが一致しません。";
            return;
        }

        SubmitButton.IsEnabled = false;
        MasterPasswordBox.Text = string.Empty;
        ConfirmPasswordBox.Text = string.Empty;
        try
        {
            await Task.Run(() =>
            {
                if (_createVault)
                {
                    _credentialVault.Create(password);
                }
                else
                {
                    _credentialVault.Unlock(password);
                }
            });
            Close(true);
        }
        catch (ArgumentException exception)
        {
            StatusText.Text = exception.Message;
        }
        catch (CryptographicException)
        {
            StatusText.Text = "マスターパスワードが正しくないか、保管庫が破損しています。";
        }
        catch (IOException exception)
        {
            StatusText.Text = $"保管庫を読み書きできませんでした: {exception.Message}";
        }
        catch (UnauthorizedAccessException exception)
        {
            StatusText.Text = $"保管庫にアクセスできませんでした: {exception.Message}";
        }
        catch (InvalidDataException exception)
        {
            StatusText.Text = exception.Message;
        }
        catch (System.Text.Json.JsonException)
        {
            StatusText.Text = "パスワード保管庫の形式が不正です。";
        }
        catch (FormatException)
        {
            StatusText.Text = "パスワード保管庫の暗号化データが不正です。";
        }
        finally
        {
            SubmitButton.IsEnabled = true;
        }
    }

    private void Cancel_Click(object? sender, RoutedEventArgs e) => Close(false);
}
