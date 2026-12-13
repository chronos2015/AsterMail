using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using AsterMail.Models;
using AsterMail.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FolkerKinzel.VCards;

namespace AsterMail.ViewModels;

public partial class MainViewModel : ViewModelBase
{
    private readonly AddressBookStore _store = new();
    private IReadOnlyList<AddressBookContact> _loadedContacts = [];

    public MainViewModel()
    {
        RefreshAddressBook();
    }

    public ObservableCollection<ContactFolder> Folders { get; } = [];

    public ObservableCollection<ContactFolder> TargetFolders { get; } = [];

    public ObservableCollection<AddressBookContact> Contacts { get; } = [];

    public string RootPath => _store.RootPath;

    public bool HasSelectedContact => SelectedContact is not null;

    [ObservableProperty]
    private ContactFolder? selectedFolder;

    [ObservableProperty]
    private ContactFolder? targetFolder;

    [ObservableProperty]
    private AddressBookContact? selectedContact;

    [ObservableProperty]
    private string searchText = string.Empty;

    [ObservableProperty]
    private string folderName = string.Empty;

    [ObservableProperty]
    private string contactName = string.Empty;

    [ObservableProperty]
    private string emailAddresses = string.Empty;

    [ObservableProperty]
    private string phoneNumbers = string.Empty;

    [ObservableProperty]
    private string organization = string.Empty;

    [ObservableProperty]
    private string title = string.Empty;

    [ObservableProperty]
    private string notes = string.Empty;

    [ObservableProperty]
    private string statusMessage = string.Empty;

    [ObservableProperty]
    private bool isEditingContact;

    partial void OnSelectedFolderChanged(ContactFolder? value)
    {
        if (value is not null)
        {
            FolderName = value.IsAllContacts ? string.Empty : value.Name;
            RefreshContacts();
        }
    }

    partial void OnSelectedContactChanged(AddressBookContact? value)
    {
        OnPropertyChanged(nameof(HasSelectedContact));
        if (value is null)
        {
            return;
        }

        ContactName = value.DisplayName == "名前未設定" ? string.Empty : value.DisplayName;
        EmailAddresses = value.EmailAddresses;
        PhoneNumbers = value.PhoneNumbers;
        Organization = value.Organization;
        Title = value.Title;
        Notes = value.Notes;
        IsEditingContact = true;

        var folderPath = Path.GetRelativePath(_store.RootPath, Path.GetDirectoryName(value.FilePath)!);
        if (folderPath == ".")
        {
            folderPath = string.Empty;
        }

        TargetFolder = TargetFolders.FirstOrDefault(folder =>
            string.Equals(folder.RelativePath, folderPath, GetPathComparison()));
    }

    partial void OnSearchTextChanged(string value) => RefreshContacts();

    public void SetRootPath(string path)
    {
        RunOperation(() =>
        {
            _store.SetRootPath(path);
            OnPropertyChanged(nameof(RootPath));
            SelectedContact = null;
            SelectedFolder = null;
            IsEditingContact = false;
            ClearContactFields();
            StatusMessage = $"保存先を変更しました: {_store.RootPath}";
            RefreshAddressBook();
        });
    }

    public void ImportFiles(IEnumerable<string> filePaths)
    {
        RunOperation(() =>
        {
            var count = _store.ImportFiles(filePaths, GetCurrentFolderPath());
            StatusMessage = $"{count}件の連絡先をインポートしました。";
            RefreshAddressBook();
        });
    }

    public void ExportSelectedContact(string filePath)
    {
        if (SelectedContact is null)
        {
            StatusMessage = "エクスポートする連絡先を選択してください。";
            return;
        }

        RunOperation(() =>
        {
            _store.ExportContact(SelectedContact, filePath);
            StatusMessage = "連絡先をVCFファイルにエクスポートしました。";
        });
    }

    public void DeleteSelectedContact()
    {
        if (SelectedContact is null)
        {
            return;
        }

        RunOperation(() =>
        {
            _store.DeleteContact(SelectedContact);
            SelectedContact = null;
            IsEditingContact = false;
            ClearContactFields();
            StatusMessage = "連絡先を削除しました。";
            RefreshAddressBook();
        });
    }

    [RelayCommand]
    private void AddContact()
    {
        SelectedContact = null;
        ClearContactFields();
        IsEditingContact = true;
        TargetFolder = TargetFolders.FirstOrDefault(folder =>
            string.Equals(folder.RelativePath, GetCurrentFolderPath(), GetPathComparison()))
            ?? TargetFolders.FirstOrDefault();
        StatusMessage = "連絡先を入力して保存してください。";
    }

    [RelayCommand]
    private void SaveContact()
    {
        if (string.IsNullOrWhiteSpace(ContactName))
        {
            StatusMessage = "名前を入力してください。";
            return;
        }

        if (TargetFolder is null)
        {
            StatusMessage = "保存先フォルダを選択してください。";
            return;
        }

        RunOperation(() =>
        {
            var builder = SelectedContact is null
                ? VCardBuilder.Create()
                : VCardBuilder.Create(SelectedContact.Card);

            builder.DisplayNames.Clear();
            builder.DisplayNames.Add(ContactName.Trim());

            builder.EMails.Clear();
            foreach (var email in SplitLines(EmailAddresses))
            {
                builder.EMails.Add(email);
            }

            builder.Phones.Clear();
            foreach (var phone in SplitLines(PhoneNumbers))
            {
                builder.Phones.Add(phone);
            }

            builder.Titles.Clear();
            foreach (var item in SplitLines(Title))
            {
                builder.Titles.Add(item);
            }

            builder.Notes.Clear();
            foreach (var item in SplitLines(Notes))
            {
                builder.Notes.Add(item);
            }

            var targetPath = TargetFolder.RelativePath;
            var savedContact = _store.SaveContact(SelectedContact, builder.VCard, targetPath);
            SelectedContact = savedContact;
            IsEditingContact = true;
            SearchText = string.Empty;
            StatusMessage = "連絡先を保存しました。";
            RefreshAddressBook(targetPath);
            SelectedContact = Contacts.FirstOrDefault(contact =>
                string.Equals(contact.FilePath, savedContact.FilePath, GetPathComparison()));
        });
    }

    [RelayCommand]
    private void CreateFolder()
    {
        RunOperation(() =>
        {
            var name = FolderName.Trim();
            _store.CreateFolder(GetCurrentFolderPath(), name);
            var createdPath = Path.Combine(GetCurrentFolderPath(), name);
            StatusMessage = $"フォルダ「{name}」を作成しました。";
            RefreshAddressBook(createdPath);
        });
    }

    [RelayCommand]
    private void RenameFolder()
    {
        if (SelectedFolder is null || SelectedFolder.IsAllContacts)
        {
            StatusMessage = "名前を変更するフォルダを選択してください。";
            return;
        }

        RunOperation(() =>
        {
            var parentPath = Path.GetDirectoryName(SelectedFolder.RelativePath) ?? string.Empty;
            var name = FolderName.Trim();
            _store.RenameFolder(SelectedFolder.RelativePath, name);
            var renamedPath = string.IsNullOrEmpty(parentPath)
                ? name
                : Path.Combine(parentPath, name);
            StatusMessage = "フォルダ名を変更しました。";
            RefreshAddressBook(renamedPath);
        });
    }

    [RelayCommand]
    private void DeleteFolder()
    {
        if (SelectedFolder is null || SelectedFolder.IsAllContacts)
        {
            StatusMessage = "削除するフォルダを選択してください。";
            return;
        }

        RunOperation(() =>
        {
            _store.DeleteEmptyFolder(SelectedFolder.RelativePath);
            StatusMessage = "空のフォルダを削除しました。";
            RefreshAddressBook();
        });
    }

    [RelayCommand]
    private void ReloadAddressBook()
    {
        StatusMessage = "アドレス帳を再読み込みしました。";
        RefreshAddressBook();
    }

    private void RefreshAddressBook(string? selectedFolderPath = null)
    {
        var previousFolderPath = selectedFolderPath ?? SelectedFolder?.RelativePath ?? string.Empty;
        IReadOnlyList<ContactFolder> folders;
        try
        {
            _loadedContacts = _store.GetContacts(out var errors);
            folders = _store.GetFolders();
            if (errors.Count > 0)
            {
                StatusMessage = $"読み込めないVCFが{errors.Count}件あります: {errors[0]}";
            }
        }
        catch (Exception exception) when (IsExpectedStorageException(exception))
        {
            _loadedContacts = [];
            folders = [new ContactFolder(string.Empty, isAllContacts: true)];
            StatusMessage = $"一部の連絡先を読み込めませんでした: {exception.Message}";
        }

        Folders.Clear();
        foreach (var folder in folders)
        {
            Folders.Add(folder);
        }

        TargetFolders.Clear();
        TargetFolders.Add(new ContactFolder(string.Empty));
        foreach (var folder in folders.Where(folder => !folder.IsAllContacts))
        {
            TargetFolders.Add(folder);
        }

        SelectedFolder = Folders.FirstOrDefault(folder =>
            string.Equals(folder.RelativePath, previousFolderPath, GetPathComparison()))
            ?? Folders.FirstOrDefault();
        RefreshContacts();
    }

    private void RefreshContacts()
    {
        var folder = SelectedFolder;
        var search = SearchText.Trim();
        var results = _loadedContacts.Where(contact =>
        {
            var relativePath = Path.GetRelativePath(_store.RootPath, Path.GetDirectoryName(contact.FilePath)!);
            if (relativePath == ".")
            {
                relativePath = string.Empty;
            }

            var inFolder = folder is null ||
                           folder.IsAllContacts ||
                           string.Equals(relativePath, folder.RelativePath, GetPathComparison());
            var matchesSearch = search.Length == 0 ||
                                contact.DisplayName.Contains(search, StringComparison.CurrentCultureIgnoreCase) ||
                                contact.EmailAddresses.Contains(search, StringComparison.CurrentCultureIgnoreCase) ||
                                contact.PhoneNumbers.Contains(search, StringComparison.CurrentCultureIgnoreCase) ||
                                contact.Organization.Contains(search, StringComparison.CurrentCultureIgnoreCase);
            return inFolder && matchesSearch;
        }).OrderBy(contact => contact.DisplayName, StringComparer.CurrentCultureIgnoreCase);

        var selectedContact = SelectedContact;
        var selectedFilePath = selectedContact?.FilePath;
        Contacts.Clear();
        foreach (var contact in results)
        {
            Contacts.Add(contact);
        }

        if (selectedFilePath is not null)
        {
            var matchingContact = Contacts.FirstOrDefault(contact =>
                string.Equals(contact.FilePath, selectedFilePath, GetPathComparison()));
            if (matchingContact is not null)
            {
                SelectedContact = matchingContact;
            }
            else if (!File.Exists(selectedFilePath))
            {
                SelectedContact = null;
                IsEditingContact = false;
                ClearContactFields();
            }
            else
            {
                SelectedContact = selectedContact;
            }
        }
    }

    private string GetCurrentFolderPath() =>
        SelectedFolder is null || SelectedFolder.IsAllContacts
            ? string.Empty
            : SelectedFolder.RelativePath;

    private void ClearContactFields()
    {
        ContactName = string.Empty;
        EmailAddresses = string.Empty;
        PhoneNumbers = string.Empty;
        Organization = string.Empty;
        Title = string.Empty;
        Notes = string.Empty;
    }

    private static IEnumerable<string> SplitLines(string value) =>
        value.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private void RunOperation(Action action)
    {
        try
        {
            action();
        }
        catch (Exception exception) when (IsExpectedStorageException(exception))
        {
            StatusMessage = $"操作に失敗しました: {exception.Message}";
        }
    }

    private static bool IsExpectedStorageException(Exception exception) =>
        exception is IOException or UnauthorizedAccessException or ArgumentException or
            InvalidOperationException or FormatException or InvalidDataException;

    private static StringComparison GetPathComparison() =>
        OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
}
