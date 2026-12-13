using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using AsterMail.Models;
using FolkerKinzel.VCards;
using FolkerKinzel.VCards.Enums;

namespace AsterMail.Services;

public sealed class AddressBookStore
{
    private string _rootPath;

    public AddressBookStore()
    {
        _rootPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            "AsterMail",
            "AddressBook");
        Directory.CreateDirectory(_rootPath);
    }

    public string RootPath => _rootPath;

    public void SetRootPath(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var fullPath = Path.GetFullPath(path);
        Directory.CreateDirectory(fullPath);
        _rootPath = fullPath;
    }

    public IReadOnlyList<ContactFolder> GetFolders()
    {
        var folders = new List<ContactFolder> { new(string.Empty, isAllContacts: true) };
        folders.AddRange(EnumerateDirectories(_rootPath)
            .Select(path => new ContactFolder(Path.GetRelativePath(_rootPath, path)))
            .OrderBy(folder => folder.RelativePath, StringComparer.CurrentCultureIgnoreCase));
        return folders;
    }

    public IReadOnlyList<AddressBookContact> GetContacts(out IReadOnlyList<string> errors)
    {
        var contacts = new List<AddressBookContact>();
        var loadErrors = new List<string>();

        foreach (var directory in EnumerateDirectoriesIncludingRoot(_rootPath))
        {
            foreach (var filePath in Directory.EnumerateFiles(directory)
                         .Where(path => string.Equals(Path.GetExtension(path), ".vcf", StringComparison.OrdinalIgnoreCase)))
            {
                try
                {
                    var cards = Vcf.Load(filePath);
                    if (cards.Count != 1)
                    {
                        throw new InvalidDataException(
                            $"Contains {cards.Count} vCards; address book files must contain exactly one contact.");
                    }

                    contacts.Add(new AddressBookContact(filePath, cards[0]));
                }
                catch (Exception exception) when (
                    exception is IOException or InvalidDataException or ArgumentException or FormatException)
                {
                    loadErrors.Add($"{Path.GetRelativePath(_rootPath, filePath)}: {exception.Message}");
                }
            }
        }

        errors = loadErrors;
        return contacts;
    }

    public void CreateFolder(string parentRelativePath, string name)
    {
        ValidateFolderName(name);
        var parentPath = GetDirectoryPath(parentRelativePath);
        var newPath = Path.Combine(parentPath, name);
        if (Directory.Exists(newPath) || File.Exists(newPath))
        {
            throw new IOException($"同じ名前のファイルまたはフォルダが既にあります: {name}");
        }

        Directory.CreateDirectory(newPath);
    }

    public void RenameFolder(string relativePath, string newName)
    {
        if (string.IsNullOrWhiteSpace(relativePath))
        {
            throw new InvalidOperationException("ルートフォルダの名前は変更できません。");
        }

        ValidateFolderName(newName);
        var sourcePath = GetDirectoryPath(relativePath);
        var destinationPath = Path.Combine(Path.GetDirectoryName(sourcePath)!, newName);
        Directory.Move(sourcePath, destinationPath);
    }

    public void DeleteEmptyFolder(string relativePath)
    {
        if (string.IsNullOrWhiteSpace(relativePath))
        {
            throw new InvalidOperationException("ルートフォルダは削除できません。");
        }

        var path = GetDirectoryPath(relativePath);
        if (Directory.EnumerateFileSystemEntries(path).Any())
        {
            throw new InvalidOperationException("連絡先またはサブフォルダがあるフォルダは削除できません。先に中身を移動してください。");
        }

        Directory.Delete(path);
    }

    public AddressBookContact SaveContact(
        AddressBookContact? existingContact,
        VCard card,
        string targetFolderRelativePath)
    {
        var targetDirectory = GetDirectoryPath(targetFolderRelativePath);
        Directory.CreateDirectory(targetDirectory);

        var targetPath = existingContact is not null &&
                         string.Equals(
                             Path.GetDirectoryName(existingContact.FilePath),
                             targetDirectory,
                             GetPathComparison())
            ? existingContact.FilePath
            : Path.Combine(targetDirectory, $"{Guid.NewGuid():N}.vcf");

        WriteCardAtomically(card, targetPath);

        if (existingContact is not null &&
            !string.Equals(existingContact.FilePath, targetPath, GetPathComparison()))
        {
            File.Delete(existingContact.FilePath);
        }

        return new AddressBookContact(targetPath, card);
    }

    public void DeleteContact(AddressBookContact contact)
    {
        File.Delete(contact.FilePath);
    }

    public int ImportFiles(IEnumerable<string> filePaths, string targetFolderRelativePath)
    {
        var cards = filePaths
            .SelectMany(filePath => Vcf.Load(filePath))
            .ToArray();

        if (cards.Length == 0)
        {
            throw new InvalidDataException("選択したファイルに連絡先がありません。");
        }

        var targetDirectory = GetDirectoryPath(targetFolderRelativePath);
        Directory.CreateDirectory(targetDirectory);

        foreach (var card in cards)
        {
            WriteCardAtomically(card, Path.Combine(targetDirectory, $"{Guid.NewGuid():N}.vcf"));
        }

        return cards.Length;
    }

    public void ExportContact(AddressBookContact contact, string filePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        var fullPath = Path.GetFullPath(filePath);
        var directory = Path.GetDirectoryName(fullPath)
            ?? throw new InvalidOperationException("出力先フォルダを取得できません。");
        Directory.CreateDirectory(directory);
        WriteCardAtomically(contact.Card, fullPath);
    }

    private string GetDirectoryPath(string relativePath)
    {
        if (string.IsNullOrWhiteSpace(relativePath))
        {
            return _rootPath;
        }

        var fullPath = Path.GetFullPath(Path.Combine(_rootPath, relativePath));
        var relativeToRoot = Path.GetRelativePath(_rootPath, fullPath);
        if (Path.IsPathRooted(relativeToRoot) ||
            relativeToRoot == ".." ||
            relativeToRoot.StartsWith($"..{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
        {
            throw new InvalidOperationException("フォルダはアドレス帳の保存先の外には作成できません。");
        }

        var currentPath = _rootPath;
        foreach (var segment in relativeToRoot.Split(
                     [Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar],
                     StringSplitOptions.RemoveEmptyEntries))
        {
            currentPath = Path.Combine(currentPath, segment);
            if (Directory.Exists(currentPath) &&
                (File.GetAttributes(currentPath) & FileAttributes.ReparsePoint) != 0)
            {
                throw new InvalidOperationException("シンボリックリンク経由のフォルダは利用できません。");
            }
        }

        return fullPath;
    }

    private static void ValidateFolderName(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (name is "." or ".." ||
            name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
            name.Contains(Path.DirectorySeparatorChar) ||
            name.Contains(Path.AltDirectorySeparatorChar))
        {
            throw new ArgumentException("フォルダ名に使用できない文字が含まれています。", nameof(name));
        }
    }

    private static IEnumerable<string> EnumerateDirectoriesIncludingRoot(string rootPath)
    {
        yield return rootPath;
        foreach (var directory in EnumerateDirectories(rootPath))
        {
            yield return directory;
        }
    }

    private static IEnumerable<string> EnumerateDirectories(string rootPath)
    {
        var pending = new Stack<string>();
        pending.Push(rootPath);

        while (pending.TryPop(out var current))
        {
            foreach (var directory in Directory.EnumerateDirectories(current))
            {
                if ((File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0)
                {
                    continue;
                }

                yield return directory;
                pending.Push(directory);
            }
        }
    }

    private static void WriteCardAtomically(VCard card, string filePath)
    {
        var version = Enum.IsDefined(card.Version) ? card.Version : VCdVersion.V4_0;
        var content = Vcf.AsString([card], version);
        var temporaryPath = Path.Combine(
            Path.GetDirectoryName(filePath)!,
            $".{Path.GetFileName(filePath)}.{Guid.NewGuid():N}.tmp");

        try
        {
            File.WriteAllText(temporaryPath, content);
            File.Move(temporaryPath, filePath, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporaryPath))
            {
                File.Delete(temporaryPath);
            }
        }
    }

    private static StringComparison GetPathComparison() =>
        OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
}
