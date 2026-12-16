using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace CMCore.Services;

internal static class TvTokenStore
{
    private static readonly SemaphoreSlim Gate = new(1, 1);

    public static async Task<string?> LoadAsync()
    {
        await Gate.WaitAsync();

        try
        {
            if (File.Exists(AppPaths.TvTokenFile))
            {
                byte[] encrypted = await File.ReadAllBytesAsync(AppPaths.TvTokenFile);
                byte[] decrypted = ProtectedData.Unprotect(encrypted, null, DataProtectionScope.CurrentUser);

                try { return Encoding.UTF8.GetString(decrypted); }
                finally { CryptographicOperations.ZeroMemory(decrypted); }
            }

            // Migrate the existing plaintext token.
            string legacyPath = Path.Combine(AppPaths.DataDirectory, "tv-token.txt");

            if (!File.Exists(legacyPath))  return null;

            string token = (await File.ReadAllTextAsync(legacyPath)).Trim();

            if (string.IsNullOrWhiteSpace(token)) return null;

            await SaveCoreAsync(token);

            return token;
        }
        finally { Gate.Release(); }
    }

    public static async Task SaveAsync(string token)
    {
        await Gate.WaitAsync();

        try { await SaveCoreAsync(token); }
        finally { Gate.Release(); }
    }

    private static async Task SaveCoreAsync(string token)
    {
        if (string.IsNullOrWhiteSpace(token)) throw new ArgumentException("Invalid TV token.");

        AppPaths.EnsureDataDirectory();

        byte[] data = Encoding.UTF8.GetBytes(token);

        string temporaryPath = AppPaths.TvTokenFile + "." + Guid.NewGuid().ToString("N") + ".tmp";

        try
        {
            byte[] encrypted = ProtectedData.Protect(data, null, DataProtectionScope.CurrentUser);

            await File.WriteAllBytesAsync(temporaryPath, encrypted);

            File.Move(temporaryPath, AppPaths.TvTokenFile, overwrite: true);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(data);

            if (File.Exists(temporaryPath)) File.Delete(temporaryPath);
        }
    }

    public static async Task ResetAsync()
    {
        await Gate.WaitAsync();

        try
        {
            string legacyPath = Path.Combine(AppPaths.DataDirectory, "tv-token.txt");

            File.Delete(legacyPath);
            File.Delete(AppPaths.TvTokenFile);
        }
        finally { Gate.Release(); }
    }
}