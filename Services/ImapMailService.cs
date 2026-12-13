using AsterMail.Models;
using MailKit;
using MailKit.Net.Imap;
using MailKit.Security;
using MailFolder = AsterMail.Models.MailFolder;

namespace AsterMail.Services;

public sealed class ImapMailService
{
    private const int MessageLimit = 50;

    public async Task TestConnectionAsync(MailAccount account, string password, CancellationToken cancellationToken = default)
    {
        using var client = new ImapClient();
        await ConnectAndAuthenticateAsync(client, account, password, cancellationToken);
        await client.DisconnectAsync(true, cancellationToken);
    }

    public async Task<IReadOnlyList<MailFolder>> GetFoldersAsync(
        MailAccount account,
        string password,
        CancellationToken cancellationToken = default)
    {
        using var client = new ImapClient();
        await ConnectAndAuthenticateAsync(client, account, password, cancellationToken);

        var folders = new List<MailFolder>();
        foreach (var personalNamespace in client.PersonalNamespaces)
        {
            var serverFolders = await client.GetFoldersAsync(
                personalNamespace,
                StatusItems.None,
                subscribedOnly: false,
                cancellationToken);
            folders.AddRange(serverFolders.Select(folder => new MailFolder(folder.Name, folder.FullName)));
        }

        await client.DisconnectAsync(true, cancellationToken);
        return folders
            .DistinctBy(folder => folder.FullName, StringComparer.Ordinal)
            .OrderBy(folder => folder.FullName, StringComparer.CurrentCultureIgnoreCase)
            .ToArray();
    }

    public async Task<IReadOnlyList<MailMessageSummary>> GetMessagesAsync(
        MailAccount account,
        string password,
        string folderFullName,
        CancellationToken cancellationToken = default)
    {
        using var client = new ImapClient();
        await ConnectAndAuthenticateAsync(client, account, password, cancellationToken);

        var folder = await client.GetFolderAsync(folderFullName, cancellationToken);
        await folder.OpenAsync(FolderAccess.ReadOnly, cancellationToken);
        var firstIndex = Math.Max(0, folder.Count - MessageLimit);
        var lastIndex = folder.Count - 1;
        if (lastIndex < firstIndex)
        {
            await client.DisconnectAsync(true, cancellationToken);
            return [];
        }

        var summaries = await folder.FetchAsync(
            firstIndex,
            lastIndex,
            MessageSummaryItems.UniqueId |
            MessageSummaryItems.Envelope |
            MessageSummaryItems.Flags |
            MessageSummaryItems.InternalDate,
            cancellationToken);

        var messages = summaries
            .Select(summary => new MailMessageSummary(
                summary.UniqueId.Id,
                summary.Envelope?.Subject ?? "(件名なし)",
                summary.Envelope?.From?.ToString() ?? "(差出人不明)",
                summary.InternalDate ?? summary.Envelope?.Date ?? DateTimeOffset.MinValue,
                summary.Flags?.HasFlag(MessageFlags.Seen) ?? false))
            .OrderByDescending(message => message.Date)
            .ToArray();

        await client.DisconnectAsync(true, cancellationToken);
        return messages;
    }

    private static async Task ConnectAndAuthenticateAsync(
        ImapClient client,
        MailAccount account,
        string password,
        CancellationToken cancellationToken)
    {
        var socketOptions = account.Security switch
        {
            ImapSecurityOption.SslOnConnect => SecureSocketOptions.SslOnConnect,
            ImapSecurityOption.StartTls => SecureSocketOptions.StartTls,
            _ => throw new InvalidOperationException("未対応のIMAP暗号化設定です."),
        };

        await client.ConnectAsync(account.ImapHost, account.ImapPort, socketOptions, cancellationToken);
        await client.AuthenticateAsync(account.Username, password, cancellationToken);
    }
}
