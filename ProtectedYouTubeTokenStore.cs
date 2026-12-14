using System.Security.Cryptography;
using System.Text;
using Google.Apis.Util.Store;
using Newtonsoft.Json;

namespace Clipper98;

/// <summary>DPAPI-protected OAuth token store. One instance per account profile folder (default: the legacy single-account folder).</summary>
public sealed class ProtectedYouTubeTokenStore(string? folder = null) : IDataStore
{
    private static readonly string DefaultStoreFolder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Clipper98", "YouTubeAuth");

    private readonly string _storeFolder = folder ?? DefaultStoreFolder;

    public string StoreFolder => _storeFolder;

    public async Task StoreAsync<T>(string key, T value)
    {
        Directory.CreateDirectory(_storeFolder);
        var json = JsonConvert.SerializeObject(value);
        var encrypted = ProtectedData.Protect(Encoding.UTF8.GetBytes(json), null, DataProtectionScope.CurrentUser);
        await File.WriteAllBytesAsync(GetPath<T>(key), encrypted);
    }

    public async Task<T> GetAsync<T>(string key)
    {
        var path = GetPath<T>(key);
        if (!File.Exists(path)) return default!;
        var encrypted = await File.ReadAllBytesAsync(path);
        var json = Encoding.UTF8.GetString(ProtectedData.Unprotect(encrypted, null, DataProtectionScope.CurrentUser));
        return JsonConvert.DeserializeObject<T>(json)!;
    }

    public Task DeleteAsync<T>(string key)
    {
        var path = GetPath<T>(key);
        if (File.Exists(path)) File.Delete(path);
        return Task.CompletedTask;
    }

    public Task ClearAsync()
    {
        if (Directory.Exists(_storeFolder))
            Directory.Delete(_storeFolder, true);
        return Task.CompletedTask;
    }

    private string GetPath<T>(string key)
    {
        var identity = $"{typeof(T).AssemblyQualifiedName}|{key}";
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(identity)));
        return Path.Combine(_storeFolder, hash + ".bin");
    }
}
