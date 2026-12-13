namespace AsterMail.Models;

public sealed class MailAccount
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public string Name { get; set; } = string.Empty;

    public string EmailAddress { get; set; } = string.Empty;

    public string ImapHost { get; set; } = string.Empty;

    public int ImapPort { get; set; } = 993;

    public ImapSecurityOption Security { get; set; } = ImapSecurityOption.SslOnConnect;

    public string Username { get; set; } = string.Empty;
}

public enum ImapSecurityOption
{
    SslOnConnect,
    StartTls,
}
