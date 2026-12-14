using System.Security.Cryptography;
using System.Text.Json;

namespace Ro3Emu.Server.Rathena;

/// <summary>
/// The rAthena user name and password of each RO3 account that signed in with them, kept across restarts in
/// <c>&lt;DataDir&gt;/rathena/credentials.bin</c>. The RO3 client signs in again with its saved SDK token (valid 24 h, kept
/// in the database) after a server restart and sends no password, so without this the account would play without its
/// rAthena character. Encrypted with AES-GCM under a random key in <c>credentials.key</c> next to it: this keeps the
/// passwords out of the file alone (a backup, a log, a copy), not from whoever can read the whole data folder.
/// </summary>
internal sealed class RathenaCredentialStore(string dir)
{
    private const int KeyBytes = 32, NonceBytes = 12, TagBytes = 16;

    private readonly string _keyPath = Path.Combine(dir, "credentials.key");
    private readonly string _dataPath = Path.Combine(dir, "credentials.bin");
    private readonly Lock _gate = new();

    public Dictionary<string, (string User, string Pass)> Load()
    {
        var result = new Dictionary<string, (string User, string Pass)>(StringComparer.OrdinalIgnoreCase);
        lock (_gate)
        {
            try
            {
                if (!File.Exists(_keyPath) || !File.Exists(_dataPath)) return result;
                var key = File.ReadAllBytes(_keyPath);
                var blob = File.ReadAllBytes(_dataPath);
                if (key.Length != KeyBytes || blob.Length < NonceBytes + TagBytes) return result;
                var plain = new byte[blob.Length - NonceBytes - TagBytes];
                using (var aes = new AesGcm(key, TagBytes))
                    aes.Decrypt(blob.AsSpan(0, NonceBytes), blob.AsSpan(NonceBytes + TagBytes), blob.AsSpan(NonceBytes, TagBytes), plain);
                foreach (var (account, pair) in JsonSerializer.Deserialize<Dictionary<string, string[]>>(plain) ?? [])
                    if (pair is [var user, var pass]) result[account] = (user, pass);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or CryptographicException or JsonException) { }
        }
        return result;
    }

    /// <returns>false when the file could not be written (the credentials then last until the server stops).</returns>
    public bool Save(IEnumerable<KeyValuePair<string, (string User, string Pass)>> credentials)
    {
        var plain = JsonSerializer.SerializeToUtf8Bytes(credentials.ToDictionary(c => c.Key, c => new[] { c.Value.User, c.Value.Pass }));
        lock (_gate)
        {
            try
            {
                Directory.CreateDirectory(dir);
                var key = File.Exists(_keyPath) ? File.ReadAllBytes(_keyPath) : [];
                if (key.Length != KeyBytes)
                {
                    key = RandomNumberGenerator.GetBytes(KeyBytes);
                    File.WriteAllBytes(_keyPath, key);
                }
                var blob = new byte[NonceBytes + TagBytes + plain.Length];
                RandomNumberGenerator.Fill(blob.AsSpan(0, NonceBytes));
                using (var aes = new AesGcm(key, TagBytes))
                    aes.Encrypt(blob.AsSpan(0, NonceBytes), plain, blob.AsSpan(NonceBytes + TagBytes), blob.AsSpan(NonceBytes, TagBytes));
                string temp = _dataPath + ".tmp";
                File.WriteAllBytes(temp, blob);
                File.Move(temp, _dataPath, overwrite: true);
                return true;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or CryptographicException) { return false; }
        }
    }
}
