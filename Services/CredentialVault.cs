using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AsterMail.Models;

namespace AsterMail.Services;

public sealed class CredentialVault
{
    private const int CurrentVersion = 1;
    private const int Iterations = 600_000;
    private const int SaltSize = 16;
    private const int KeySize = 32;
    private const int NonceSize = 12;
    private const int TagSize = 16;

    private static readonly JsonSerializerOptions JsonOptions = new();

    private readonly string _filePath;
    private VaultPayload? _payload;
    private byte[]? _key;
    private byte[]? _salt;
    private int _iterations = Iterations;

    public CredentialVault()
        : this(Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "AsterMail"))
    {
    }

    internal CredentialVault(string directoryPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directoryPath);
        Directory.CreateDirectory(directoryPath);
        _filePath = Path.Combine(directoryPath, "credentials.vault");
    }

    public bool IsInitialized => File.Exists(_filePath);

    public bool IsUnlocked => _key is not null && _payload is not null;

    public void Create(string masterPassword)
    {
        if (IsInitialized)
        {
            throw new InvalidOperationException("パスワード保管庫は既に作成されています。");
        }

        ValidateMasterPassword(masterPassword);
        _salt = RandomNumberGenerator.GetBytes(SaltSize);
        _key = DeriveKey(masterPassword, _salt, _iterations);
        _payload = new VaultPayload();
        try
        {
            Persist();
        }
        catch
        {
            Lock();
            throw;
        }
    }

    public void Unlock(string masterPassword)
    {
        if (!IsInitialized)
        {
            throw new InvalidOperationException("パスワード保管庫がまだ作成されていません。");
        }

        Lock();
        var contents = JsonSerializer.Deserialize<VaultFile>(File.ReadAllText(_filePath), JsonOptions)
                       ?? throw new InvalidDataException("パスワード保管庫の形式が不正です。");
        if (contents.Version != CurrentVersion ||
            contents.Iterations < 100_000 ||
            contents.Iterations > 10_000_000)
        {
            throw new InvalidDataException("サポートされていないパスワード保管庫形式です。");
        }

        var salt = Convert.FromBase64String(contents.Salt);
        var nonce = Convert.FromBase64String(contents.Nonce);
        var tag = Convert.FromBase64String(contents.Tag);
        var ciphertext = Convert.FromBase64String(contents.Ciphertext);
        if (salt.Length != SaltSize || nonce.Length != NonceSize || tag.Length != TagSize)
        {
            throw new InvalidDataException("パスワード保管庫の暗号化データが不正です。");
        }

        var key = DeriveKey(masterPassword, salt, contents.Iterations);
        try
        {
            var plaintext = new byte[ciphertext.Length];
            try
            {
                using (var aes = new AesGcm(key, TagSize))
                {
                    aes.Decrypt(
                        nonce,
                        ciphertext,
                        tag,
                        plaintext,
                        BuildAssociatedData(contents.Version, contents.Iterations, salt));
                }

                var payload = JsonSerializer.Deserialize<VaultPayload>(plaintext, JsonOptions)
                              ?? throw new InvalidDataException("パスワード保管庫の内容が不正です。");
                _key = key;
                _salt = salt;
                _iterations = contents.Iterations;
                _payload = payload;
            }
            finally
            {
                CryptographicOperations.ZeroMemory(plaintext);
            }
        }
        catch
        {
            CryptographicOperations.ZeroMemory(key);
            throw;
        }
    }

    public bool TryGetPassword(Guid accountId, out string password)
    {
        EnsureUnlocked();
        return _payload!.Passwords.TryGetValue(accountId.ToString("N"), out password!);
    }

    public bool HasPassword(Guid accountId)
    {
        EnsureUnlocked();
        return _payload!.Passwords.ContainsKey(accountId.ToString("N"));
    }

    public IReadOnlyList<MailAccount> GetAccounts()
    {
        EnsureUnlocked();
        return _payload!.Accounts
            .Select(account => new MailAccount
            {
                Id = account.Id,
                Name = account.Name,
                EmailAddress = account.EmailAddress,
                ImapHost = account.ImapHost,
                ImapPort = account.ImapPort,
                Security = account.Security,
                Username = account.Username,
            })
            .OrderBy(account => account.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToArray();
    }

    public void SaveAccount(MailAccount account, string? password)
    {
        EnsureUnlocked();
        ArgumentNullException.ThrowIfNull(account);

        var existingIndex = _payload!.Accounts.FindIndex(existing => existing.Id == account.Id);
        var previousAccount = existingIndex < 0 ? null : _payload.Accounts[existingIndex];
        if (existingIndex < 0)
        {
            _payload.Accounts.Add(CloneAccount(account));
        }
        else
        {
            _payload.Accounts[existingIndex] = CloneAccount(account);
        }

        var passwordKey = account.Id.ToString("N");
        var hadPassword = _payload.Passwords.TryGetValue(passwordKey, out var previousPassword);
        if (!string.IsNullOrEmpty(password))
        {
            _payload.Passwords[passwordKey] = password;
        }

        try
        {
            Persist();
        }
        catch
        {
            if (existingIndex < 0)
            {
                _payload.Accounts.RemoveAll(existing => existing.Id == account.Id);
            }
            else
            {
                _payload.Accounts[existingIndex] = previousAccount!;
            }

            if (hadPassword)
            {
                _payload.Passwords[passwordKey] = previousPassword!;
            }
            else
            {
                _payload.Passwords.Remove(passwordKey);
            }

            throw;
        }
    }

    public void DeleteAccount(Guid accountId)
    {
        EnsureUnlocked();
        var removedAccounts = _payload!.Accounts.Where(account => account.Id == accountId).ToArray();
        var key = accountId.ToString("N");
        var hadPassword = _payload.Passwords.Remove(key, out var password);
        _payload.Accounts.RemoveAll(account => account.Id == accountId);
        try
        {
            Persist();
        }
        catch
        {
            _payload.Accounts.AddRange(removedAccounts);
            if (hadPassword)
            {
                _payload.Passwords[key] = password!;
            }

            throw;
        }
    }

    public void Lock()
    {
        if (_key is not null)
        {
            CryptographicOperations.ZeroMemory(_key);
        }

        _key = null;
        _salt = null;
        _payload = null;
    }

    private void Persist()
    {
        EnsureUnlocked();
        var plaintext = JsonSerializer.SerializeToUtf8Bytes(_payload, JsonOptions);
        try
        {
            var nonce = RandomNumberGenerator.GetBytes(NonceSize);
            var ciphertext = new byte[plaintext.Length];
            var tag = new byte[TagSize];
            using (var aes = new AesGcm(_key!, TagSize))
            {
                aes.Encrypt(
                    nonce,
                    plaintext,
                    ciphertext,
                    tag,
                    BuildAssociatedData(CurrentVersion, _iterations, _salt!));
            }

            var file = new VaultFile
            {
                Version = CurrentVersion,
                Iterations = _iterations,
                Salt = Convert.ToBase64String(_salt!),
                Nonce = Convert.ToBase64String(nonce),
                Tag = Convert.ToBase64String(tag),
                Ciphertext = Convert.ToBase64String(ciphertext),
            };
            WriteFileAtomically(file);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintext);
        }
    }

    private void WriteFileAtomically(VaultFile file)
    {
        var temporaryPath = $"{_filePath}.{Guid.NewGuid():N}.tmp";
        try
        {
            File.WriteAllText(temporaryPath, JsonSerializer.Serialize(file, JsonOptions));
            File.Move(temporaryPath, _filePath, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporaryPath))
            {
                File.Delete(temporaryPath);
            }
        }
    }

    private void EnsureUnlocked()
    {
        if (!IsUnlocked)
        {
            throw new InvalidOperationException("パスワード保管庫を解除してください。");
        }
    }

    private static void ValidateMasterPassword(string masterPassword)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(masterPassword);
        if (masterPassword.Length < 12)
        {
            throw new ArgumentException("マスターパスワードは12文字以上にしてください。", nameof(masterPassword));
        }
    }

    private static byte[] DeriveKey(string masterPassword, byte[] salt, int iterations) =>
        Rfc2898DeriveBytes.Pbkdf2(
            masterPassword,
            salt,
            iterations,
            HashAlgorithmName.SHA256,
            KeySize);

    private static byte[] BuildAssociatedData(int version, int iterations, byte[] salt) =>
        Encoding.UTF8.GetBytes(
            $"AsterMail.CredentialVault|{version}|{iterations}|{Convert.ToBase64String(salt)}");

    private static MailAccount CloneAccount(MailAccount account) => new()
    {
        Id = account.Id,
        Name = account.Name,
        EmailAddress = account.EmailAddress,
        ImapHost = account.ImapHost,
        ImapPort = account.ImapPort,
        Security = account.Security,
        Username = account.Username,
    };

    private sealed class VaultFile
    {
        public VaultFile()
        {
        }

        public int Version { get; set; }

        public int Iterations { get; set; }

        public string Salt { get; set; } = string.Empty;

        public string Nonce { get; set; } = string.Empty;

        public string Tag { get; set; } = string.Empty;

        public string Ciphertext { get; set; } = string.Empty;
    }

    private sealed class VaultPayload
    {
        public VaultPayload()
        {
        }

        public List<MailAccount> Accounts { get; set; } = [];

        public Dictionary<string, string> Passwords { get; set; } = new(StringComparer.Ordinal);
    }
}
