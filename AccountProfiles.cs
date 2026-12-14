using System.Text.Json;
using System.Text.Json.Serialization;

namespace Clipper98;

/// <summary>One YouTube account profile (pack v2 multi-account). Tokens live in an isolated per-alias folder; this record only holds routing metadata.</summary>
public sealed class AccountProfile
{
    [JsonPropertyName("alias")]
    public string Alias { get; set; } = string.Empty;

    [JsonPropertyName("target_market")]
    public string TargetMarket { get; set; } = "custom";

    [JsonPropertyName("channel_title")]
    public string ChannelTitle { get; set; } = string.Empty;

    [JsonPropertyName("channel_id")]
    public string ChannelId { get; set; } = string.Empty;

    [JsonPropertyName("token_dir")]
    public string TokenDir { get; set; } = string.Empty;

    [JsonPropertyName("blacklist_tab")]
    public string BlacklistTab { get; set; } = string.Empty;

    [JsonPropertyName("spreadsheet_id")]
    public string SpreadsheetId { get; set; } = string.Empty;

    [JsonPropertyName("skill_path")]
    public string SkillPath { get; set; } = string.Empty;

    [JsonPropertyName("enabled")]
    public bool Enabled { get; set; } = true;
}

public static class AccountProfileService
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    /// <summary>accounts/ sits next to the exe (override with CLIPPER98_ACCOUNTS_DIR for tests/automation).</summary>
    public static string AccountsDir
    {
        get
        {
            var overrideDir = Environment.GetEnvironmentVariable("CLIPPER98_ACCOUNTS_DIR");
            return string.IsNullOrWhiteSpace(overrideDir)
                ? Path.Combine(AppContext.BaseDirectory, "accounts")
                : Path.GetFullPath(overrideDir);
        }
    }

    public static string ProfilesPath => Path.Combine(AccountsDir, "profiles.json");

    public static List<AccountProfile> Load()
    {
        try
        {
            if (!File.Exists(ProfilesPath)) return [];
            var json = File.ReadAllText(ProfilesPath);
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind == JsonValueKind.Object
                && root.TryGetProperty("profiles", out var profilesElement)
                && profilesElement.ValueKind == JsonValueKind.Array)
            {
                return profilesElement.Deserialize<List<AccountProfile>>(JsonOptions) ?? [];
            }
            return JsonSerializer.Deserialize<List<AccountProfile>>(json, JsonOptions) ?? [];
        }
        catch
        {
            return [];
        }
    }

    public static void Save(IReadOnlyList<AccountProfile> profiles)
    {
        Directory.CreateDirectory(AccountsDir);
        File.WriteAllText(ProfilesPath, JsonSerializer.Serialize(profiles, JsonOptions));
    }

    public static AccountProfile? FindByAlias(string alias) =>
        Load().FirstOrDefault(p => !string.IsNullOrWhiteSpace(p.Alias)
            && p.Alias.Equals(alias.Trim(), StringComparison.OrdinalIgnoreCase));

    public static string TokenFolderFor(AccountProfile profile)
    {
        var dir = string.IsNullOrWhiteSpace(profile.TokenDir) ? profile.Alias : profile.TokenDir;
        return Path.IsPathRooted(dir) ? dir : Path.Combine(AccountsDir, dir);
    }

    public static string NormalizeMarket(string? raw)
    {
        var value = (raw ?? string.Empty).Trim().ToUpperInvariant();
        return value switch
        {
            "US" => "US",
            "ID" => "ID",
            _ => "custom"
        };
    }

    public static string DefaultBlacklistTab(string market) => NormalizeMarket(market) switch
    {
        "US" => "US",
        "ID" => "ID",
        _ => "RINGKAS"
    };

    public static string DefaultSpreadsheetId(string market) => NormalizeMarket(market) switch
    {
        // Tab ID lives in its own tracker; US/RINGKAS share the other one (see skills in the pack).
        "ID" => "1BtfN-BhXka7SxNvaOHcoDiIqrr6jmKFXWhbfmdvOGgc",
        _ => "1PH4NNxgstavot2zDIVBPgL36MfKjjpSRhRyzlZU2VOU"
    };

    public static string DefaultSkillPath(string market) => NormalizeMarket(market) switch
    {
        "US" => "skills/clipper-us/SKILL.md",
        "ID" => "skills/clipper-id/SKILL.md",
        _ => "skills/clipper-ringkas/SKILL.md"
    };

    public static string ResolveSkillPath(string? skillArg, string market)
    {
        if (string.IsNullOrWhiteSpace(skillArg)) return DefaultSkillPath(market);
        var value = skillArg.Trim().Replace('\\', '/');
        if (value.EndsWith(".md", StringComparison.OrdinalIgnoreCase)) return value;
        return value.TrimEnd('/') + "/SKILL.md";
    }

    public static string SanitizeAlias(string? raw, string market)
    {
        var fallback = NormalizeMarket(market).ToLowerInvariant() + "_main";
        if (string.IsNullOrWhiteSpace(raw)) return fallback;
        var cleaned = new string(raw.Trim().Select(c =>
            char.IsLetterOrDigit(c) || c is '-' or '_' ? c : '-').ToArray()).Trim('-', '_');
        return cleaned.Length == 0 ? fallback : cleaned;
    }

    public static void ValidateClientSecrets(string json)
    {
        using var document = JsonDocument.Parse(json);
        if (!document.RootElement.TryGetProperty("installed", out var installed)
            || !installed.TryGetProperty("client_id", out _)
            || !installed.TryGetProperty("client_secret", out _))
            throw new InvalidOperationException(
                "Choose the JSON file for an OAuth client with application type Desktop app. Enable YouTube Data API v3 in the same Google Cloud project first.");
    }

    /// <summary>Runs the browser OAuth consent once, reads the authenticated channel, and upserts the profile (re-login of the same alias replaces its tokens).</summary>
    public static async Task<AccountProfile> AddAccountAsync(
        string? aliasArg,
        string marketArg,
        string? skillArg,
        string clientSecretsJson,
        string? browserPath,
        IProgress<JobProgress>? progress,
        CancellationToken ct)
    {
        ValidateClientSecrets(clientSecretsJson);
        var market = NormalizeMarket(marketArg);
        var profiles = Load();
        var alias = SanitizeAlias(aliasArg, market);

        var existing = profiles.FirstOrDefault(p => p.Alias.Equals(alias, StringComparison.OrdinalIgnoreCase));
        var tokenFolder = Path.Combine(AccountsDir, alias);
        Directory.CreateDirectory(tokenFolder);

        progress?.Report(JobProgress.Stage($"Opening browser OAuth consent for account '{alias}' ({market})..."));
        var uploader = new YouTubeUploadService();
        using var service = await uploader.ConnectAsync(clientSecretsJson, browserPath, ct, tokenFolder);
        var (channelId, channelTitle) = await uploader.GetActiveChannelAsync(service, ct);
        if (string.IsNullOrWhiteSpace(channelId))
            throw new InvalidOperationException("Google sign-in finished but no YouTube channel was returned. Accept the YouTube permissions and try again.");

        var profile = existing ?? new AccountProfile();
        profile.Alias = alias;
        profile.TargetMarket = market;
        profile.ChannelTitle = channelTitle;
        profile.ChannelId = channelId;
        profile.TokenDir = alias;
        if (string.IsNullOrWhiteSpace(profile.BlacklistTab)) profile.BlacklistTab = DefaultBlacklistTab(market);
        if (string.IsNullOrWhiteSpace(profile.SpreadsheetId)) profile.SpreadsheetId = DefaultSpreadsheetId(market);
        profile.SkillPath = ResolveSkillPath(skillArg, market);
        profile.Enabled = true;

        profiles.RemoveAll(p => p.Alias.Equals(alias, StringComparison.OrdinalIgnoreCase));
        profiles.Add(profile);
        Save(profiles);
        progress?.Report(JobProgress.Stage($"Account '{alias}' saved: {channelTitle} ({channelId}) [{market}]"));
        return profile;
    }
}
