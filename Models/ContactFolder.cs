using System.IO;

namespace AsterMail.Models;

public sealed class ContactFolder
{
    public ContactFolder(string relativePath, bool isAllContacts = false)
    {
        RelativePath = relativePath;
        IsAllContacts = isAllContacts;
    }

    public string RelativePath { get; }

    public bool IsAllContacts { get; }

    public string Name => IsAllContacts
        ? "すべての連絡先"
        : string.IsNullOrEmpty(RelativePath) ? "ルート" : Path.GetFileName(RelativePath);

    public override string ToString() =>
        IsAllContacts || string.IsNullOrEmpty(RelativePath)
            ? Name
            : RelativePath.Replace(Path.DirectorySeparatorChar, '/');
}
