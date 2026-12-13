namespace AsterMail.Models;

public sealed record MailMessageSummary(
    uint UniqueId,
    string Subject,
    string Sender,
    DateTimeOffset Date,
    bool IsRead);
