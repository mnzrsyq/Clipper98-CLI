using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Google.Apis.Upload;
using Google.Apis.YouTube.v3;

namespace Clipper98;

/// <summary>
/// Command-line front end for Clipper98. The GUI (no arguments) and this CLI share the
/// exact same pipeline services (ClipPipeline, CompositeVideoCompiler, YtDlpService,
/// WhisperService) so a render from the terminal produces the same MP4 as a render
/// from the window. Progress goes to stdout (JSON lines with --json), errors to stderr,
/// and the exit code is 0 = success, 1 = render/tool failure, 2 = usage error.
/// </summary>
public static class CliProgram
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool FreeConsole();

    /// <summary>True when the process was started with arguments that belong to the CLI.</summary>
    public static bool IsCliMode(string[] args)
    {
        if (args.Length == 0) return false;
        var first = args[0].Trim().ToLowerInvariant();
        return first is not ("gui" or "--gui");
    }

    /// <summary>GUI mode runs without a console window (the project builds as a console-subsystem Exe so the CLI can pipe output).</summary>
    public static void DetachConsole()
    {
        try { FreeConsole(); } catch { /* no console attached */ }
    }

    private sealed class UsageException(string message) : Exception(message);

    public static async Task<int> RunAsync(string[] args)
    {
        try { Console.OutputEncoding = Encoding.UTF8; Console.InputEncoding = Encoding.UTF8; } catch { }
        using var cts = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };
        try
        {
            return await DispatchAsync(args, cts.Token);
        }
        catch (UsageException ex)
        {
            Console.Error.WriteLine("error: " + ex.Message);
            Console.Error.WriteLine("Run 'Clipper98 help' for usage.");
            return 2;
        }
        catch (OperationCanceledException)
        {
            Console.Error.WriteLine("error: canceled");
            return 130;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("ERROR: " + ex.Message);
            return 1;
        }
    }

    private static async Task<int> DispatchAsync(string[] args, CancellationToken ct)
    {
        var first = args[0].Trim().ToLowerInvariant();
        switch (first)
        {
            case "--help":
            case "-h":
            case "help":
                Console.Out.WriteLine(args.Length > 1 ? HelpFor(args[1]) : FullHelp);
                return 0;
            case "--version":
            case "-v":
            case "version":
                Console.Out.WriteLine("Clipper98 " + VersionString());
                return 0;
            case "doctor":
                return await DoctorAsync(Opts.Parse(args.AsSpan(1).ToArray(), allowPositional: false), ct);
            case "setup":
                return await SetupAsync(Opts.Parse(args.AsSpan(1).ToArray(), allowPositional: false), ct);
            case "probe":
            case "info":
                return await ProbeAsync(Opts.Parse(args.AsSpan(1).ToArray()), ct);
            case "render":
                return await RenderCommandAsync(args.AsSpan(1).ToArray(), forceManifest: false, ct);
            case "manifest":
                return await RenderCommandAsync(args.AsSpan(1).ToArray(), forceManifest: true, ct);
            case "animated":
                return await AnimatedCommandAsync(args.AsSpan(1).ToArray(), ct);
            case "--render-cli":
                return await LegacyRenderCliAsync(args, ct);
            case "--headless":
                // Autonomous entry point (pack v2): --headless --manifest <job.py> [--account <alias>] [--auto-upload] [--dry-run]
                if (args.Length < 2) throw new UsageException("Usage: Clipper98 --headless --manifest <job.py> [--account <alias>] [--auto-upload] [--dry-run]");
                return await RenderCommandAsync(args.AsSpan(1).ToArray(), forceManifest: false, ct);
            case "--add-account":
                return await AddAccountCommandAsync(args.AsSpan(1).ToArray(), ct);
            case "accounts":
                if (args.Length > 1 && args[1].Equals("add", StringComparison.OrdinalIgnoreCase))
                    return await AddAccountCommandAsync(args.AsSpan(2).ToArray(), ct);
                return await AccountsListAsync(args.AsSpan(1).ToArray(), ct);
            case "clear-cache":
            case "clearcache":
                return await ClearCacheAsync(args.AsSpan(1).ToArray(), ct);
            default:
                if (first.StartsWith('-'))
                    throw new UsageException($"Unknown command '{args[0]}'.");
                // Bare shorthand: Clipper98 <url|file|manifest.py> [options]
                return await RenderCommandAsync(args, forceManifest: false, ct);
        }
    }

    private static string VersionString()
    {
        var version = typeof(CliProgram).Assembly.GetName().Version;
        return version is null ? "3.0.0" : $"{version.Major}.{version.Minor}.{version.Build}";
    }

    // ================================ argument parsing ================================

    private sealed class Opts
    {
        private static readonly HashSet<string> ValueFlags =
        [
            "output-dir", "out", "outdir", "output", "start", "end", "segments", "title", "name", "id",
            "url", "manifest", "job", "lang", "language", "subtitle-source", "tts-provider", "tts-voice",
            "tts-rate", "tts-volume", "tts-pitch", "ratio", "sequence-ratio", "content-ratio", "frame",
            "preset", "font", "font-file", "font-size", "text-color", "highlight-color", "highlight-mode",
            "text-case", "position-y", "max-lines", "outline", "parallel", "threads", "cpu-preset",
            "encoder-mode", "priority", "only", "intro-mode", "voice", "watermark", "market", "day", "slot",
            "hook", "youtube-title", "hero-frame", "components", "sensitivity", "account", "client-secrets", "browser"
        ];

        private static readonly HashSet<string> BoolFlags =
        [
            "json", "quiet", "dry-run", "list", "subtitles", "no-subtitles", "narration", "no-narration",
            "no-smart-crop", "preserve-full-frame", "smart-crop", "intro-subtitles", "no-intro-subtitles",
            "include-unselected", "all", "tools-only", "no-model", "with-model", "animated",
            "headless", "auto-upload", "add-account",
            "opening-motion", "no-opening-motion", "uppercase", "lowercase", "bold", "no-bold",
            "word-by-word", "no-highlight", "help", "version", "force"
        ];

        private readonly Dictionary<string, string?> _values = new(StringComparer.OrdinalIgnoreCase);

        public List<string> Positional { get; } = [];

        public bool Has(string name) => _values.ContainsKey(name);

        public string? Get(params string[] names)
        {
            foreach (var name in names)
                if (_values.TryGetValue(name, out var value)) return value;
            return null;
        }

        public bool? GetBool(string trueName, string? falseName, bool? fallback)
        {
            if (Has(trueName)) return true;
            if (falseName is not null && Has(falseName)) return false;
            return fallback;
        }

        public double GetDouble(string name, double fallback)
        {
            var raw = Get(name);
            if (string.IsNullOrWhiteSpace(raw)) return fallback;
            if (!double.TryParse(raw.Replace(',', '.'), NumberStyles.Float, Inv, out var value))
                throw new UsageException($"Option --{name} expects a number, got '{raw}'.");
            return value;
        }

        public int GetInt(string name, int fallback)
        {
            var raw = Get(name);
            if (string.IsNullOrWhiteSpace(raw)) return fallback;
            if (!int.TryParse(raw, NumberStyles.Integer, Inv, out var value))
                throw new UsageException($"Option --{name} expects an integer, got '{raw}'.");
            return value;
        }

        public static Opts Parse(string[] args, bool allowPositional = true)
        {
            var opts = new Opts();
            for (var i = 0; i < args.Length; i++)
            {
                var token = args[i];
                if (token == "--")
                {
                    for (i++; i < args.Length; i++) opts.AddPositional(args[i], allowPositional);
                    break;
                }
                if (token.StartsWith("--", StringComparison.Ordinal))
                {
                    var body = token[2..];
                    var eq = body.IndexOf('=');
                    var name = eq >= 0 ? body[..eq] : body;
                    string? value = eq >= 0 ? body[(eq + 1)..] : null;
                    if (name.Equals("smart-crop", StringComparison.OrdinalIgnoreCase) && value is null
                        && i + 1 < args.Length && IsSensitivity(args[i + 1]))
                    {
                        value = args[++i];
                    }
                    else if (value is null && ValueFlags.Contains(name))
                    {
                        if (i + 1 >= args.Length || args[i + 1].StartsWith('-'))
                            throw new UsageException($"Option --{name} needs a value.");
                        value = args[++i];
                    }
                    else if (value is null && !BoolFlags.Contains(name))
                    {
                        throw new UsageException($"Unknown option --{name}.");
                    }
                    opts._values[name] = value;
                    continue;
                }
                if (token.StartsWith('-') && token.Length > 1)
                {
                    switch (token)
                    {
                        case "-h": opts._values["help"] = null; break;
                        case "-v": opts._values["version"] = null; break;
                        case "-o":
                            if (i + 1 >= args.Length) throw new UsageException("Option -o needs a value.");
                            opts._values["output-dir"] = args[++i];
                            break;
                        default:
                            throw new UsageException($"Unknown option '{token}'.");
                    }
                    continue;
                }
                opts.AddPositional(token, allowPositional);
            }
            return opts;
        }

        private void AddPositional(string token, bool allowPositional)
        {
            if (!allowPositional) throw new UsageException($"Unexpected argument '{token}'.");
            Positional.Add(token);
        }

        private static bool IsSensitivity(string value) =>
            value.Equals("strict", StringComparison.OrdinalIgnoreCase)
            || value.Equals("balanced", StringComparison.OrdinalIgnoreCase)
            || value.Equals("aggressive", StringComparison.OrdinalIgnoreCase);
    }

    private static double ParseSeconds(string raw, string optionName)
    {
        raw = raw.Trim();
        if (double.TryParse(raw.Replace(',', '.'), NumberStyles.Float, Inv, out var seconds)
            && double.IsFinite(seconds))
            return seconds;
        var parts = raw.Split(':');
        if (parts.Length is 2 or 3
            && parts.All(part => double.TryParse(part.Replace(',', '.'), NumberStyles.Float, Inv, out _)))
        {
            var values = parts.Select(part => double.Parse(part.Replace(',', '.'), Inv)).ToArray();
            return values.Length == 2
                ? values[0] * 60 + values[1]
                : values[0] * 3600 + values[1] * 60 + values[2];
        }
        throw new UsageException($"Option {optionName} expects seconds or mm:ss, got '{raw}'.");
    }

    private static List<KeptSegment> ParseSegments(string raw)
    {
        var segments = new List<KeptSegment>();
        foreach (var piece in raw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var dash = piece.IndexOf('-');
            if (dash <= 0) throw new UsageException($"Segment '{piece}' must look like start-end (e.g. 10-25,5).");
            var start = ParseSeconds(piece[..dash], "--segments");
            var end = ParseSeconds(piece[(dash + 1)..], "--segments");
            ValidateRange(start, end, $"segment '{piece}'");
            segments.Add(new KeptSegment { StartSeconds = start, EndSeconds = end, Reason = "CLI --segments" });
        }
        if (segments.Count == 0) throw new UsageException("--segments needs at least one start-end range.");
        return segments.OrderBy(segment => segment.StartSeconds).ToList();
    }

    private static void ValidateRange(double start, double end, string what)
    {
        if (!double.IsFinite(start) || !double.IsFinite(end) || start < 0 || end <= start)
            throw new UsageException($"Invalid {what}: end must be greater than start and start must be >= 0.");
    }

    private static string NormalizeLanguage(string? raw, string fallback)
    {
        if (string.IsNullOrWhiteSpace(raw)) return fallback;
        var value = raw.Trim().ToLowerInvariant();
        return value switch
        {
            "auto" => "auto",
            _ when value.StartsWith("en", StringComparison.Ordinal) => "en",
            _ when value.StartsWith("id", StringComparison.Ordinal) || value.StartsWith("in", StringComparison.Ordinal) => "id",
            _ when value.Length is 2 or 5 => value[..2],
            _ => fallback
        };
    }

    // ================================ progress ================================

    private sealed class ConsoleProgress(string prefix = "", bool json = false, bool quiet = false) : IProgress<JobProgress>
    {
        private readonly object _lock = new();
        private double? _lastPercent;

        public void Report(JobProgress value)
        {
            string? line;
            lock (_lock)
            {
                if (json)
                {
                    line = JsonSerializer.Serialize(new
                    {
                        type = value.Kind == ProgressKind.Download ? "download" : "stage",
                        clip = prefix,
                        message = value.Message,
                        percent = value.Percent,
                        size = value.Size,
                        speed = value.Speed,
                        eta = value.Eta
                    });
                    Console.Out.WriteLine(line);
                    return;
                }
                if (quiet) return;
                if (value.Kind == ProgressKind.Download)
                {
                    if (value.Percent is { } percent && _lastPercent is { } last && Math.Abs(percent - last) < 1) return;
                    _lastPercent = value.Percent;
                    var parts = new List<string>();
                    if (value.Percent is { } p) parts.Add($"{p:0}%");
                    if (!string.IsNullOrWhiteSpace(value.Size)) parts.Add(value.Size);
                    if (!string.IsNullOrWhiteSpace(value.Speed)) parts.Add(value.Speed);
                    if (!string.IsNullOrWhiteSpace(value.Eta)) parts.Add("eta " + value.Eta);
                    line = $"[{prefix}] {value.Message}" + (parts.Count > 0 ? " · " + string.Join(" · ", parts) : "");
                }
                else
                {
                    line = string.IsNullOrWhiteSpace(prefix) ? value.Message : $"[{prefix}] {value.Message}";
                }
            }
            if (!string.IsNullOrWhiteSpace(line)) Console.Out.WriteLine(line.Trim());
        }
    }

    private sealed class TeeProgress(IProgress<JobProgress> first, IProgress<JobProgress> second) : IProgress<JobProgress>
    {
        public void Report(JobProgress value)
        {
            first.Report(value);
            second.Report(value);
        }
    }

    private sealed class FileProgress(string path) : IProgress<JobProgress>
    {
        private static readonly object Lock = new();

        public void Report(JobProgress value)
        {
            var line = JsonSerializer.Serialize(value) + Environment.NewLine;
            lock (Lock) File.AppendAllText(path, line, Encoding.UTF8);
        }
    }

    // ================================ resolved render options ================================

    private sealed class ResolvedRender
    {
        public required string OutputFolder { get; init; }
        public required CaptionStyle Style { get; init; }
        public required ThumbnailHookStyle ThumbnailStyle { get; init; }
        public required string SubtitleSource { get; init; }
        public required bool UseSubtitles { get; init; }
        public required bool UseNarration { get; init; }
        public required TtsOptions Tts { get; init; }
        public required string SequenceRatio { get; init; }       // effective (never "source")
        public required bool PreserveAspectRatio { get; init; }
        public required string ContentRatio { get; init; }
        public required string SmartCropSensitivity { get; init; }
        public required bool PreserveFullFrame { get; init; }
        public required string FramePngPath { get; init; }
        public required RenderPerformanceOptions Performance { get; init; }
        public required string IntroMode { get; init; }           // auto | composite | none
        public required bool IntroSubtitles { get; init; }
        public required bool Json { get; init; }
        public required bool Quiet { get; init; }
        public required int Parallel { get; init; }
        public string? AccountAlias { get; init; }
        public required bool AutoUpload { get; init; }
        public string? LanguageOverride { get; init; }
        public string? TtsVoiceOverride { get; init; }
    }

    private static ResolvedRender ResolveRender(Opts opts, AppSettings settings, bool isCondensed)
    {
        var json = opts.Has("json");
        var quiet = opts.Has("quiet");

        var outputFolder = opts.Get("output-dir", "out", "output")
            ?? (string.IsNullOrWhiteSpace(settings.OutputFolder)
                ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "Clipper98")
                : settings.OutputFolder);
        outputFolder = Path.GetFullPath(outputFolder);

        var useSubtitles = opts.GetBool("subtitles", "no-subtitles",
            isCondensed ? settings.UseCondensedSubtitles : settings.UseShortClipSubtitles) ?? true;

        var useNarration = isCondensed
            && (opts.GetBool("narration", "no-narration", settings.UseNarration) ?? false);

        var subtitleSource = (opts.Get("subtitle-source") ?? "whisper").Trim();
        if (!subtitleSource.Equals("whisper", StringComparison.OrdinalIgnoreCase)
            && !subtitleSource.Equals("auto", StringComparison.OrdinalIgnoreCase))
            throw new UsageException($"--subtitle-source expects 'whisper' or 'auto', got '{subtitleSource}'.");

        var provider = (opts.Get("tts-provider") ?? "edge").Trim().ToLowerInvariant();
        if (provider is not ("edge" or "fish"))
            throw new UsageException($"--tts-provider expects 'edge' or 'fish', got '{provider}'.");
        var tts = new TtsOptions
        {
            Provider = provider,
            Voice = provider.Equals("fish") ? settings.TtsVoice : settings.TtsVoice,
            RatePercent = opts.Has("tts-rate") ? opts.GetInt("tts-rate", 0) : settings.TtsRatePercent,
            VolumePercent = opts.Has("tts-volume") ? opts.GetInt("tts-volume", 100) : settings.TtsVolumePercent,
            OriginalVolumePercent = settings.TtsVolumePercent,
            PitchCents = opts.Has("tts-pitch") ? opts.GetInt("tts-pitch", 0) : settings.TtsPitchCents
        };
        if (opts.Get("tts-voice") is { } voice) tts.Voice = voice;
        if (provider.Equals("fish") && string.IsNullOrWhiteSpace(settings.FishApiKey) && useNarration)
            Console.Error.WriteLine("warning: Fish Audio selected but no API key is saved in settings (GUI > Voice Settings). Edge-TTS needs no key: --tts-provider edge");

        var ratioRaw = (opts.Get("ratio", "sequence-ratio")
            ?? (isCondensed ? settings.CondensedSequenceRatio : settings.SequenceRatio)
            ?? "9:16").Trim();
        var preserveAspect = ratioRaw.Equals("source", StringComparison.OrdinalIgnoreCase);
        var sequenceRatio = preserveAspect ? "9:16" : ratioRaw;
        if (sequenceRatio is not ("9:16" or "16:9" or "1:1" or "4:5"))
            throw new UsageException($"--ratio expects 9:16, 16:9, 4:5, 1:1 or source, got '{ratioRaw}'.");

        var contentRatio = (opts.Get("content-ratio") ?? (isCondensed ? settings.CondensedContentAreaRatio : settings.ContentAreaRatio) ?? "9:16").Trim();
        var sensitivity = (opts.Get("sensitivity", "smart-crop") ?? settings.SmartCropSensitivity ?? "balanced").Trim().ToLowerInvariant();
        if (opts.Has("smart-crop") && opts.Get("smart-crop") is null) sensitivity = settings.SmartCropSensitivity ?? "balanced";
        if (sensitivity is not ("strict" or "balanced" or "aggressive"))
            throw new UsageException($"Smart crop sensitivity expects strict, balanced or aggressive, got '{sensitivity}'.");

        var preserveFullFrame = opts.Has("preserve-full-frame") || opts.Has("no-smart-crop") || !settings.SmartCropEnabled;

        var framePng = isCondensed ? "" : (opts.Get("frame") ?? settings.FramePngPath ?? "");
        if (!string.IsNullOrWhiteSpace(framePng) && !File.Exists(framePng))
            throw new UsageException($"Frame PNG not found: {framePng}");

        var performance = settings.Performance ?? new RenderPerformanceOptions();
        performance = new RenderPerformanceOptions
        {
            EncoderMode = opts.Get("encoder-mode") ?? performance.EncoderMode,
            CpuPreset = opts.Get("cpu-preset") ?? performance.CpuPreset,
            MaxParallelClips = opts.Has("parallel") ? Math.Max(1, opts.GetInt("parallel", 1)) : 1,
            MaxThreads = opts.Has("threads") ? Math.Max(1, opts.GetInt("threads", 0)) : performance.MaxThreads,
            ProcessPriority = opts.Get("priority") ?? performance.ProcessPriority
        };

        var introMode = (opts.Get("intro-mode") ?? "auto").Trim().ToLowerInvariant();
        if (introMode is not ("auto" or "composite" or "none"))
            throw new UsageException($"--intro-mode expects auto, composite or none, got '{introMode}'.");
        var introSubtitles = opts.GetBool("intro-subtitles", "no-intro-subtitles", true) ?? true;

        return new ResolvedRender
        {
            OutputFolder = outputFolder,
            Style = ResolveStyle(opts, settings),
            ThumbnailStyle = settings.ThumbnailHookStyle ?? new ThumbnailHookStyle(),
            SubtitleSource = subtitleSource,
            UseSubtitles = useSubtitles,
            UseNarration = useNarration,
            Tts = tts,
            SequenceRatio = sequenceRatio,
            PreserveAspectRatio = preserveAspect,
            ContentRatio = contentRatio,
            SmartCropSensitivity = sensitivity,
            PreserveFullFrame = preserveFullFrame,
            FramePngPath = framePng,
            Performance = performance,
            IntroMode = introMode,
            IntroSubtitles = introSubtitles,
            Json = json,
            Quiet = quiet,
            Parallel = performance.MaxParallelClips,
            AccountAlias = opts.Get("account"),
            AutoUpload = opts.Has("auto-upload"),
            LanguageOverride = opts.Get("lang", "language"),
            TtsVoiceOverride = deviceVoice(opts)
        };

        static string? deviceVoice(Opts o) => o.Get("tts-voice");
    }

    private static TtsOptions TtsForLanguage(ResolvedRender resolved, string language)
    {
        var tts = new TtsOptions
        {
            Provider = resolved.Tts.Provider,
            Voice = resolved.Tts.Voice,
            RatePercent = resolved.Tts.RatePercent,
            VolumePercent = resolved.Tts.VolumePercent,
            OriginalVolumePercent = resolved.Tts.OriginalVolumePercent,
            PitchCents = resolved.Tts.PitchCents
        };
        if (resolved.TtsVoiceOverride is null && tts.Provider.Equals("edge", StringComparison.OrdinalIgnoreCase))
        {
            tts.Voice = language.StartsWith("en", StringComparison.OrdinalIgnoreCase) ? "en-US-GuyNeural" : "id-ID-ArdiNeural";
        }
        return tts;
    }

    // ================================ caption styles ================================

    private static CaptionStyle CloneStyle(CaptionStyle s) => new()
    {
        FontName = s.FontName,
        FontFilePath = s.FontFilePath,
        FontBold = s.FontBold,
        FontItalic = s.FontItalic,
        FontSize = s.FontSize,
        LetterSpacing = s.LetterSpacing,
        LineSpacing = s.LineSpacing,
        TextColor = s.TextColor,
        HighlightColor = s.HighlightColor,
        HighlightMode = s.HighlightMode,
        Outline = s.Outline,
        HighlightEnabled = s.HighlightEnabled,
        GlowEnabled = s.GlowEnabled,
        ShadowEnabled = s.ShadowEnabled,
        WordByWord = s.WordByWord,
        PositionY = s.PositionY,
        MaxLines = s.MaxLines,
        TextCase = s.TextCase,
        AnimationPreset = s.AnimationPreset,
        OutlineColor = s.OutlineColor,
        ShadowColor = s.ShadowColor,
        ShadowDepth = s.ShadowDepth,
        SoftBlur = s.SoftBlur,
        NeonGlow = s.NeonGlow
    };

    private static CaptionStyle BuiltinStyle(int index) => index switch
    {
        0 => new CaptionStyle
        {
            FontName = "Segoe UI", FontBold = true, FontSize = 100, TextColor = "White", HighlightColor = "Yellow",
            HighlightMode = "color", HighlightEnabled = true, Outline = 5, TextCase = "sentence", AnimationPreset = "highlight"
        },
        1 => new CaptionStyle
        {
            FontName = "Segoe UI", FontBold = true, FontSize = 80, TextColor = "White", HighlightColor = "Yellow",
            HighlightMode = "color", HighlightEnabled = false, Outline = 3, TextCase = "sentence", AnimationPreset = "none"
        },
        2 => new CaptionStyle
        {
            FontName = "Segoe UI", FontBold = true, FontSize = 120, TextColor = "White", HighlightColor = "Yellow",
            HighlightMode = "color", HighlightEnabled = true, Outline = 6, TextCase = "sentence", AnimationPreset = "highlight"
        },
        3 => new CaptionStyle
        {
            FontName = "Montserrat ExtraBold", FontBold = false, FontSize = 120, TextColor = "#FFFFFF", HighlightColor = "#00E676",
            HighlightMode = "color", Outline = 10, ShadowEnabled = false, SoftBlur = 0, TextCase = "uppercase", AnimationPreset = "pop"
        },
        4 => new CaptionStyle
        {
            FontName = "Anton", FontBold = false, FontSize = 120, LetterSpacing = 1, TextColor = "#FFD60A", HighlightColor = "#FFFFFF",
            HighlightMode = "color", Outline = 10, ShadowEnabled = true, ShadowDepth = 8, ShadowColor = "#000000", SoftBlur = 0,
            TextCase = "uppercase", AnimationPreset = "slam"
        },
        5 => new CaptionStyle
        {
            FontName = "Poppins ExtraBold", FontBold = false, FontSize = 105, TextColor = "#FFFFFF", HighlightColor = "#7C3AED",
            HighlightMode = "box", Outline = 3, ShadowEnabled = false, SoftBlur = 0, TextCase = "sentence", AnimationPreset = "karaoke-box"
        },
        6 => new CaptionStyle
        {
            FontName = "Poppins SemiBold", FontBold = false, FontSize = 92, TextColor = "#FFFFFF", HighlightColor = "#FFD60A",
            HighlightMode = "color", Outline = 4, ShadowEnabled = true, ShadowDepth = 3, SoftBlur = 2.5, TextCase = "sentence", AnimationPreset = "fade-slide"
        },
        _ => new CaptionStyle
        {
            FontName = "Archivo Black", FontBold = false, FontSize = 105, LetterSpacing = 1, TextColor = "#FFFFFF", HighlightColor = "#00F0FF",
            HighlightMode = "color", Outline = 7, OutlineColor = "#FF2FB9", ShadowEnabled = false, SoftBlur = 0.8, NeonGlow = true,
            TextCase = "uppercase", AnimationPreset = "pop"
        }
    };

    private static CaptionStyle SkillStyle(string kind)
    {
        var style = new CaptionStyle
        {
            FontName = "Bebas Neue",
            FontBold = true,
            FontSize = 90,
            PositionY = 1420,
            MaxLines = 1,
            WordByWord = false,
            TextCase = "uppercase",
            AnimationPreset = "highlight",
            Outline = 6,
            ShadowEnabled = true
        };
        switch (kind)
        {
            case "word":
                style.TextColor = "#FFFFFF";
                style.HighlightColor = "#00E676";
                style.HighlightMode = "color";
                style.GlowEnabled = false;
                break;
            case "pink":
                style.TextColor = "#FF69B4";
                style.HighlightColor = "#FFFF00";
                style.HighlightMode = "box";
                style.GlowEnabled = true;
                break;
            default: // box
                style.TextColor = "#FFFFFF";
                style.HighlightColor = "#FFFF00";
                style.HighlightMode = "box";
                style.GlowEnabled = false;
                break;
        }
        return style;
    }

    private static CaptionStyle ResolveStyle(Opts opts, AppSettings settings)
    {
        CaptionStyle style;
        var preset = opts.Get("preset")?.Trim();
        if (preset is not null)
        {
            style = ResolvePresetName(preset, settings, required: true)!;
        }
        else if (settings.SavedCaptionStyle is not null)
        {
            style = CloneStyle(settings.SavedCaptionStyle);
        }
        else if (!string.IsNullOrWhiteSpace(settings.SelectedSubtitlePreset))
        {
            style = ResolvePresetName(settings.SelectedSubtitlePreset, settings, required: false) ?? BuiltinStyle(0);
        }
        else
        {
            style = BuiltinStyle(0);
        }

        if (opts.Get("font") is { } font) { style.FontName = font; style.FontFilePath = ""; }
        if (opts.Get("font-file") is { } fontFile) style.FontFilePath = Path.GetFullPath(fontFile);
        if (opts.Has("font-size")) style.FontSize = opts.GetInt("font-size", style.FontSize);
        if (opts.GetBool("bold", "no-bold", null) is { } bold) style.FontBold = bold;
        if (opts.Get("text-color") is { } textColor) style.TextColor = textColor;
        if (opts.Get("highlight-color") is { } highlightColor) style.HighlightColor = highlightColor;
        if (opts.Get("highlight-mode") is { } mode)
        {
            var m = mode.Trim().ToLowerInvariant();
            if (m is not ("box" or "color" or "none")) throw new UsageException($"--highlight-mode expects box, color or none, got '{mode}'.");
            style.HighlightMode = m == "box" ? "box" : "color";
            style.HighlightEnabled = m != "none";
        }
        if (opts.Has("no-highlight")) style.HighlightEnabled = false;
        if (opts.Get("text-case") is { } textCase) style.TextCase = textCase.Trim().ToLowerInvariant();
        if (opts.Has("uppercase")) style.TextCase = "uppercase";
        if (opts.Has("lowercase")) style.TextCase = "lowercase";
        if (opts.Has("position-y")) style.PositionY = opts.GetInt("position-y", style.PositionY);
        if (opts.Has("max-lines")) style.MaxLines = Math.Max(1, opts.GetInt("max-lines", 2));
        if (opts.Has("outline")) style.Outline = opts.GetInt("outline", style.Outline);
        if (opts.Has("word-by-word")) style.WordByWord = true;
        return style;
    }

    private static CaptionStyle? ResolvePresetName(string preset, AppSettings settings, bool required)
    {
        var key = preset.Trim().ToLowerInvariant();
        switch (key)
        {
            case "none":
                return new CaptionStyle();
            case "box":
            case "highlight-box":
            case "highlight-active-box":
                return SkillStyle("box");
            case "word":
            case "highlight-word":
            case "highlight-active-word":
                return SkillStyle("word");
            case "pink":
            case "highlight-pink":
            case "highlight-box-pink":
            case "pink-box":
                return SkillStyle("pink");
        }
        if (key.StartsWith("builtin:", StringComparison.Ordinal)
            || (key.StartsWith("builtin") && int.TryParse(key["builtin".Length..].TrimStart(':', '#'), out _))
            || int.TryParse(key, out _))
        {
            var digits = key.StartsWith("builtin") ? key["builtin".Length..].TrimStart(':', '#') : key;
            if (int.TryParse(digits, out var index) && index is >= 0 and <= 7)
                return BuiltinStyle(index);
            if (required) throw new UsageException($"Preset '{preset}' is out of range. Use builtin:0 .. builtin:7.");
            return null;
        }
        var name = key.StartsWith("saved:", StringComparison.Ordinal) ? preset.Trim()["saved:".Length..] : preset.Trim();
        var saved = (settings.SubtitlePresets ?? [])
            .FirstOrDefault(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (saved is not null) return CloneStyle(saved.Style);
        if (required)
            throw new UsageException($"Unknown subtitle preset '{preset}'. Use box, word, pink, builtin:0-7, none, or a saved preset name.");
        return null;
    }

    // ================================ render: shared core ================================

    private sealed record ClipSpec(
        string Url,
        string Title,
        ClipCandidate Clip,
        string Language,
        bool IsLocalFile);

    private static async Task<int> RenderSpecsAsync(
        IReadOnlyList<ClipSpec> specs,
        ResolvedRender resolved,
        AppSettings settings,
        CompositeJobManifest? compositeManifest,
        Dictionary<string, string>? compositePaths,
        Dictionary<string, double>? compositeOffsets,
        CancellationToken ct,
        UploadContext? upload = null)
    {
        if (resolved.UseNarration && specs.Any(s => s.Clip.KeptSegments.Count == 0))
            throw new UsageException("Narration voice-over is only available for condensed/segmented renders. Use --segments or a condense manifest.");

        var outputs = new List<string>();
        var failures = new List<string>();
        var gate = new SemaphoreSlim(Math.Max(1, resolved.Parallel));
        var sync = new object();

        async Task RenderOneAsync(ClipSpec spec)
        {
            if (resolved.Parallel > 1) await gate.WaitAsync(ct);
            try
            {
                var clip = spec.Clip;
                var compositeJob = compositeManifest?.Jobs.FirstOrDefault(
                    j => string.Equals(j.ClipId, clip.Name, StringComparison.OrdinalIgnoreCase));
                var progress = new ConsoleProgress(clip.Name, resolved.Json, resolved.Quiet);
                var renderClip = new ClipCandidate
                {
                    Name = clip.Name,
                    Start = clip.Start,
                    End = clip.End,
                    HeroFrameSeconds = clip.HeroFrameSeconds,
                    SecondaryFrameSeconds = clip.SecondaryFrameSeconds,
                    ThumbnailHook = clip.ThumbnailHook,
                    ThumbnailFontName = clip.ThumbnailFontName,
                    EnableOpeningMotion = clip.EnableOpeningMotion,
                    EnableColdOpenVo = settings.EnableColdOpenVo,
                    OpeningMotionDurationSeconds = clip.OpeningMotionDurationSeconds,
                    OpeningTransitionPreset = clip.OpeningTransitionPreset,
                    PreserveFullFrame = clip.PreserveFullFrame || resolved.PreserveFullFrame,
                    Hook = compositeJob is not null ? string.Empty : clip.Hook,
                    Reason = clip.Reason,
                    Caption = clip.Caption,
                    Hashtags = clip.Hashtags,
                    YouTubeTitle = clip.YouTubeTitle,
                    YouTubeDescription = clip.YouTubeDescription,
                    TargetMarket = clip.TargetMarket,
                    MarketLanguage = spec.Language,
                    PublishDay = clip.PublishDay,
                    PublishSlot = clip.PublishSlot,
                    SourceId = clip.SourceId,
                    SourceUrl = clip.SourceUrl,
                    SourceTitle = clip.SourceTitle,
                    SourceDurationSeconds = clip.SourceDurationSeconds,
                    KeptSegments = clip.KeptSegments,
                    Composite = clip.Composite
                };

                var clipUseSubtitles = compositeJob is not null && resolved.IntroSubtitles ? false : resolved.UseSubtitles;
                var subtitleSource = spec.IsLocalFile ? "whisper" : resolved.SubtitleSource;
                var tts = TtsForLanguage(resolved, spec.Language);

                var output = await new ClipPipeline().RenderAsync(
                    spec.Url,
                    new ScanResult { Title = spec.Title },
                    renderClip,
                    resolved.Style,
                    resolved.ThumbnailStyle,
                    resolved.OutputFolder,
                    spec.Language,
                    subtitleSource,
                    resolved.FramePngPath,
                    clipUseSubtitles,
                    resolved.PreserveAspectRatio,
                    resolved.UseNarration,
                    tts,
                    progress,
                    ct,
                    resolved.Performance,
                    resolved.SequenceRatio,
                    resolved.ContentRatio,
                    clip.YouTubeTitle,
                    clip.YouTubeDescription,
                    clip.PublishDay,
                    clip.PublishSlot,
                    clip.TargetMarket,
                    spec.Language,
                    resolved.SmartCropSensitivity);

                if (compositeJob is not null && compositeManifest is not null && compositePaths is not null && compositeOffsets is not null)
                {
                    await ApplyCompositeIntroAsync(
                        output, compositeJob, compositeManifest, compositePaths, compositeOffsets,
                        tts, resolved.IntroSubtitles && resolved.UseSubtitles, spec.Language, resolved.Style,
                        resolved.SequenceRatio, resolved.ContentRatio, resolved.Performance, progress, ct);
                }

                lock (sync) outputs.Add(output);
                if (upload is not null)
                    await UploadRenderedAsync(spec, output, upload, progress, settings, ct);
                if (!resolved.Json && !resolved.Quiet)
                    Console.Out.WriteLine($"[{clip.Name}] DONE: {output}");
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                lock (sync) failures.Add($"{spec.Clip.Name}: {ex.Message}");
                Console.Error.WriteLine($"[{spec.Clip.Name}] ERROR: {ex.Message}");
            }
            finally
            {
                if (resolved.Parallel > 1) gate.Release();
            }
        }

        if (resolved.Parallel > 1)
            await Task.WhenAll(specs.Select(RenderOneAsync));
        else
            foreach (var spec in specs) await RenderOneAsync(spec);

        if (resolved.Json)
        {
            var uploadsJson = upload is null
                ? []
                : upload.Uploads.Select(u => new { clip = u.Clip, videoId = u.VideoId, url = u.Url }).ToList();
            Console.Out.WriteLine(JsonSerializer.Serialize(new
            {
                type = "result",
                ok = failures.Count == 0,
                outputs,
                failures,
                account = upload?.Profile.Alias,
                uploads = uploadsJson
            }));
        }
        else if (!resolved.Quiet)
        {
            foreach (var output in outputs) Console.Out.WriteLine("OUTPUT: " + output);
            Console.Out.WriteLine($"Rendered {outputs.Count} clip(s), {failures.Count} failed.");
        }
        return failures.Count == 0 ? 0 : 1;
    }

    private static string ResolveLanguage(Opts opts, ClipCandidate? clip, string? market, AppSettings settings)
    {
        if (!string.IsNullOrWhiteSpace(opts.Get("lang", "language")))
            return NormalizeLanguage(opts.Get("lang", "language"), "id");
        if (!string.IsNullOrWhiteSpace(clip?.MarketLanguage))
            return NormalizeLanguage(clip.MarketLanguage, "id");
        if (!string.IsNullOrWhiteSpace(market))
            return market.Equals("US", StringComparison.OrdinalIgnoreCase) ? "en" : "id";
        return NormalizeLanguage(settings.SubtitleLanguage, "id");
    }

    // ================================ render: single URL / file ================================

    private static async Task<int> RenderSingleAsync(string urlOrFile, Opts opts, CancellationToken ct)
    {
        var settings = SettingsStore.Load();
        var isLocal = File.Exists(urlOrFile);
        var segments = opts.Get("segments") is { } raw ? ParseSegments(raw) : null;
        var isCondensed = segments is { Count: > 0 };

        double? start = null, end = null;
        if (!isCondensed)
        {
            if (opts.Has("start")) start = ParseSeconds(opts.Get("start")!, "--start");
            if (opts.Has("end")) end = ParseSeconds(opts.Get("end")!, "--end");
            if (end is null)
            {
                if (isLocal)
                {
                    var probe = await MediaProbe.ProbeAsync(Path.GetFullPath(urlOrFile), ct);
                    end = probe.DurationSeconds ?? throw new UsageException("Could not read the local file duration; pass --end.");
                }
                else
                {
                    throw new UsageException("Render needs --end <seconds|mm:ss> (or --segments a-b,c-d). Example: render <url> --start 10 --end 40");
                }
            }
            start ??= 0;
            ValidateRange(start.Value, end.Value, "start/end");
        }

        var resolved = ResolveRender(opts, settings, isCondensed);
        var language = ResolveLanguage(opts, null, opts.Get("market"), settings);
        if (language.Equals("auto") && resolved.UseSubtitles && !isLocal)
            Console.Error.WriteLine("warning: --lang auto with Whisper uses whisper.cpp auto-detection.");

        var title = opts.Get("title");
        double? sourceDuration = null;
        if (isLocal)
        {
            var full = Path.GetFullPath(urlOrFile);
            title ??= Path.GetFileNameWithoutExtension(full);
            if (!opts.Has("dry-run"))
            {
                var probe = await MediaProbe.ProbeAsync(full, ct);
                sourceDuration = probe.DurationSeconds;
            }
            urlOrFile = full;
        }
        else if (!opts.Has("dry-run") || title is null)
        {
            if (title is null || sourceDuration is null)
            {
                var info = await new YtDlpService().GetInfoAsync(urlOrFile, ct);
                title ??= info.Title;
                sourceDuration = info.Duration;
            }
        }
        title ??= "Video";

        if (sourceDuration is > 0)
        {
            var lastEnd = isCondensed ? segments!.Max(s => s.EndSeconds) : end!.Value;
            if (lastEnd > sourceDuration.Value + 0.5)
                throw new UsageException($"End {lastEnd:0.#}s exceeds the source duration {sourceDuration.Value:0.#}s.");
        }

        var clipStart = isCondensed ? segments![0].StartSeconds : start!.Value;
        var clipEnd = isCondensed ? segments!.Max(s => s.EndSeconds) : end!.Value;
        var clip = new ClipCandidate
        {
            Name = opts.Get("name", "id") ?? "clip_01",
            Start = clipStart,
            End = clipEnd,
            KeptSegments = segments ?? [],
            HeroFrameSeconds = opts.Has("hero-frame") ? ParseSeconds(opts.Get("hero-frame")!, "--hero-frame") : null,
            Hook = opts.Get("hook") ?? "",
            YouTubeTitle = opts.Get("youtube-title") ?? title,
            TargetMarket = opts.Get("market") ?? "",
            PublishDay = opts.Get("day") ?? "",
            PublishSlot = opts.Has("slot") ? opts.GetInt("slot", 0) : 0,
            SourceUrl = isLocal ? "" : urlOrFile,
            SourceTitle = title,
            SourceDurationSeconds = sourceDuration,
            MarketLanguage = language,
            PreserveFullFrame = opts.Has("preserve-full-frame") || opts.Has("no-smart-crop")
        };

        var uploadProfile = ResolveAccountProfile(resolved, null, opts.Get("market"), required: resolved.AutoUpload);

        if (opts.Has("dry-run"))
        {
            PrintDryRunSingle(urlOrFile, clip, language, resolved, isLocal, uploadProfile);
            return 0;
        }

        UploadContext? uploadCtx = null;
        if (resolved.AutoUpload)
        {
            var uploadProgress = new ConsoleProgress("upload", resolved.Json, resolved.Quiet);
            uploadCtx = await CreateUploadContextAsync(uploadProfile!, settings, uploadProgress, ct);
        }

        var spec = new ClipSpec(urlOrFile, title, clip, language, isLocal);
        try
        {
            return await RenderSpecsAsync([spec], resolved, settings, null, null, null, ct, uploadCtx);
        }
        finally
        {
            uploadCtx?.Dispose();
        }
    }

    private static void PrintDryRunSingle(string urlOrFile, ClipCandidate clip, string language, ResolvedRender resolved, bool isLocal, AccountProfile? uploadProfile = null)
    {
        Console.Out.WriteLine("DRY RUN - no rendering will happen.");
        Console.Out.WriteLine($"Source        : {urlOrFile}{(isLocal ? " (local file)" : "")}");
        Console.Out.WriteLine($"Clip          : {clip.Name}  {clip.Start:0.###}s - {clip.End:0.###}s" +
            (clip.KeptSegments.Count > 0 ? $"  ({clip.KeptSegments.Count} segments)" : ""));
        Console.Out.WriteLine($"Output folder : {resolved.OutputFolder}");
        Console.Out.WriteLine($"Language      : {language}");
        Console.Out.WriteLine($"Subtitles     : {(resolved.UseSubtitles ? resolved.SubtitleSource : "off")}  preset font={resolved.Style.FontName} size={resolved.Style.FontSize} mode={resolved.Style.HighlightMode}");
        Console.Out.WriteLine($"Ratio         : {resolved.SequenceRatio} (content {resolved.ContentRatio}, preserve aspect: {resolved.PreserveAspectRatio})");
        Console.Out.WriteLine($"Smart crop    : {(clip.PreserveFullFrame || resolved.PreserveFullFrame ? "off (full frame)" : resolved.SmartCropSensitivity)}");
        Console.Out.WriteLine($"Narration     : {(resolved.UseNarration ? resolved.Tts.Provider + " / " + resolved.Tts.Voice : "off")}");
        if (uploadProfile is not null)
            Console.Out.WriteLine($"Account       : {uploadProfile.Alias} ({uploadProfile.ChannelTitle}) [{uploadProfile.TargetMarket}]{(resolved.AutoUpload ? " + auto-upload" : "")}");
    }

    // ================================ render: CLIPPER_JOB manifest ================================

    private static async Task<int> RenderManifestAsync(string manifestPath, Opts opts, bool forceManifest, CancellationToken ct)
    {
        var fullPath = Path.GetFullPath(manifestPath);
        if (!File.Exists(fullPath)) throw new UsageException($"Manifest not found: {manifestPath}");
        var looksLikeJob = fullPath.EndsWith(".py", StringComparison.OrdinalIgnoreCase)
            || File.ReadAllText(fullPath).TrimStart('\uFEFF', ' ', '\t', '\r', '\n').StartsWith("CLIPPER_JOB", StringComparison.Ordinal);
        if (!looksLikeJob && !forceManifest)
            return await RenderSingleAsync(manifestPath, opts, ct);

        var settings = SettingsStore.Load();
        var (manifest, clips, warning) = ClipperJobScript.Load(fullPath);
        if (!string.IsNullOrWhiteSpace(warning))
            Console.Error.WriteLine("warning: " + warning);

        var isCondensed = manifest.Mode.Equals("condense", StringComparison.OrdinalIgnoreCase);
        var resolved = ResolveRender(opts, settings, isCondensed);

        if (opts.Get("only") is { } onlyRaw)
        {
            var wanted = onlyRaw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            var unknown = wanted.Except(clips.Select(c => c.Name), StringComparer.OrdinalIgnoreCase).ToList();
            if (unknown.Count > 0)
                throw new UsageException($"--only references unknown clip(s): {string.Join(", ", unknown)}. Available: {string.Join(", ", clips.Select(c => c.Name))}");
            clips = clips.Where(c => wanted.Contains(c.Name)).ToList();
        }
        else if (!opts.Has("include-unselected"))
        {
            var selected = clips.Where(c => c.IsSelected).ToList();
            if (selected.Count == 0)
                throw new UsageException("No clips are selected in the manifest. Pass --include-unselected or --only <clip_id>.");
            clips = selected;
        }
        if (clips.Count == 0) throw new UsageException("The manifest contains no clips to render.");

        var sourcesById = new Dictionary<string, ClipperJobSource>(StringComparer.OrdinalIgnoreCase);
        foreach (var source in manifest.Sources)
            if (!string.IsNullOrWhiteSpace(source.SourceId)) sourcesById[source.SourceId] = source;
        if (!string.IsNullOrWhiteSpace(manifest.Source?.Url)
            && !sourcesById.ContainsKey("source_01")
            && string.IsNullOrWhiteSpace(manifest.Source.SourceId))
            sourcesById["source_01"] = new ClipperJobSource { SourceId = "source_01", Url = manifest.Source.Url, Title = manifest.Source.Title, Language = manifest.Source.Language };
        var fallbackUrl = manifest.Source?.Url?.Trim() ?? "";

        string UrlFor(ClipCandidate clip)
        {
            if (!string.IsNullOrWhiteSpace(clip.SourceUrl)) return clip.SourceUrl;
            if (!string.IsNullOrWhiteSpace(clip.SourceId) && sourcesById.TryGetValue(clip.SourceId, out var source)
                && !string.IsNullOrWhiteSpace(source.Url)) return source.Url;
            return fallbackUrl;
        }

        var specs = new List<ClipSpec>();
        var probedTitles = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var clip in clips)
        {
            var url = UrlFor(clip);
            if (string.IsNullOrWhiteSpace(url))
                throw new UsageException($"Clip {clip.Name} has no source URL in the manifest.");
            var language = ResolveLanguage(opts, clip, clip.TargetMarket, settings);
            var title = !string.IsNullOrWhiteSpace(clip.SourceTitle) ? clip.SourceTitle : (opts.Get("title") ?? "");
            if (string.IsNullOrWhiteSpace(title) && !opts.Has("dry-run"))
            {
                if (!probedTitles.TryGetValue(url, out title))
                {
                    title = (await new YtDlpService().GetInfoAsync(url, ct)).Title;
                    probedTitles[url] = title;
                }
            }
            if (string.IsNullOrWhiteSpace(title)) title = "Video";
            var isLocal = File.Exists(url);
            specs.Add(new ClipSpec(url, title, clip, language, isLocal));
        }

        // Multi-account routing (pack v2): CLI --account > manifest "account" > single enabled profile for the market.
        var uploadProfile = ResolveAccountProfile(resolved, manifest.Account, manifest.TargetMarket, required: resolved.AutoUpload);
        UploadContext? uploadCtx = null;
        if (resolved.AutoUpload && !opts.Has("dry-run"))
        {
            var uploadProgress = new ConsoleProgress("upload", resolved.Json, resolved.Quiet);
            uploadCtx = await CreateUploadContextAsync(uploadProfile!, settings, uploadProgress, ct);
        }

        // Composite intro jobs (mirrors the GUI Tab-1 flow).
        CompositeJobManifest? compositeManifest = null;
        Dictionary<string, string>? compositePaths = null;
        Dictionary<string, double>? compositeOffsets = null;
        var wantsComposite = resolved.IntroMode is "auto" or "composite"
            && specs.Any(s => s.Clip.Composite?.Segments is { Count: > 0 });
        if (wantsComposite)
        {
            var jobs = specs
                .Where(s => s.Clip.Composite?.Segments is { Count: > 0 })
                .Select(s => new CompositeClipJob
                {
                    ClipId = s.Clip.Name,
                    PrimarySourceId = s.Clip.SourceId,
                    Segments = s.Clip.Composite!.Segments
                })
                .ToList();
            compositeManifest = new CompositeJobManifest
            {
                Canvas = manifest.CompositeDefaults?.Canvas ?? new CompositeCanvasConfig(),
                VoiceProfile = manifest.CompositeDefaults?.VoiceProfile ?? new CompositeVoiceProfile(),
                Jobs = jobs
            };
        }

        if (opts.Has("dry-run"))
        {
            Console.Out.WriteLine("DRY RUN - no rendering will happen.");
            Console.Out.WriteLine($"Manifest      : {fullPath}");
            Console.Out.WriteLine($"Mode          : {manifest.Mode}  ·  market: {(string.IsNullOrWhiteSpace(manifest.TargetMarket) ? "(per clip)" : manifest.TargetMarket)}");
            Console.Out.WriteLine($"Subtitle src  : {(resolved.UseSubtitles ? resolved.SubtitleSource : "off")}  ·  narration: {(resolved.UseNarration ? "on (" + resolved.Tts.Provider + ")" : "off")}");
            Console.Out.WriteLine($"Output folder : {resolved.OutputFolder}  ·  ratio {resolved.SequenceRatio} (content {resolved.ContentRatio})");
            if (uploadProfile is not null)
                Console.Out.WriteLine($"Account       : {uploadProfile.Alias} ({uploadProfile.ChannelTitle}) [{uploadProfile.TargetMarket}]" + (resolved.AutoUpload ? " + auto-upload" : ""));
            foreach (var spec in specs)
            {
                var clip = spec.Clip;
                var composite = compositeManifest?.Jobs.Any(j => j.ClipId.Equals(clip.Name, StringComparison.OrdinalIgnoreCase)) == true;
                var kept = clip.KeptSegments.Count > 0
                    ? string.Join(", ", clip.KeptSegments.Select(s => $"{s.StartSeconds:0.#}-{s.EndSeconds:0.#}s"))
                    : $"{clip.Start:0.#}-{clip.End:0.#}s";
                Console.Out.WriteLine($"  {clip.Name,-10} [{spec.Language}] {kept}  {(composite ? "composite intro  " : "")} {spec.Url}");
            }
            return 0;
        }

        if (compositeManifest is not null)
        {
            var progress = new ConsoleProgress("composite", resolved.Json, resolved.Quiet);
            (compositePaths, compositeOffsets) = await PrepareCompositeSourcesAsync(
                manifest, compositeManifest, fallbackUrl, progress, ct);
        }

        try
        {
            return await RenderSpecsAsync(specs, resolved, settings, compositeManifest, compositePaths, compositeOffsets, ct, uploadCtx);
        }
        finally
        {
            uploadCtx?.Dispose();
        }
    }

    private static async Task<int> RenderCommandAsync(string[] args, bool forceManifest, CancellationToken ct)
    {
        var opts = Opts.Parse(args);
        if (opts.Has("help"))
        {
            Console.Out.WriteLine(HelpFor("render"));
            return 0;
        }
        var manifestArg = opts.Get("manifest", "job");
        if (manifestArg is not null)
            return await RenderManifestAsync(manifestArg, opts, forceManifest: true, ct);

        var target = opts.Positional.FirstOrDefault() ?? opts.Get("url");
        if (target is null)
            throw new UsageException(forceManifest
                ? "Usage: Clipper98 manifest <job.py> [options]"
                : "Usage: Clipper98 render <youtube-url|local-file> --start <s> --end <s> [options]\n       Clipper98 render --manifest <job.py> [options]");

        var isManifestFile = target.EndsWith(".py", StringComparison.OrdinalIgnoreCase)
            || (!File.Exists(target) && !Uri.TryCreate(target, UriKind.Absolute, out _) && target.Contains('.'));
        if (forceManifest || isManifestFile)
            return await RenderManifestAsync(target, opts, forceManifest, ct);
        return await RenderSingleAsync(target, opts, ct);
    }

    // ================================ composite (mirrors MainWindow) ================================

    private static async Task<(Dictionary<string, string> Paths, Dictionary<string, double> Offsets)> PrepareCompositeSourcesAsync(
        ClipperJobManifest manifest, CompositeJobManifest compositeManifest, string fallbackUrl,
        IProgress<JobProgress> progress, CancellationToken ct)
    {
        var ytdlp = new YtDlpService();
        var srcCacheDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Clipper98", "Cache", "composite_sources");
        Directory.CreateDirectory(srcCacheDir);

        static string CacheKey(string url, double start, double end)
        {
            var raw = $"{url}|{start:0.00}|{end:0.00}";
            var hash = SHA256.HashData(Encoding.UTF8.GetBytes(raw));
            return Convert.ToHexString(hash)[..16].ToLowerInvariant();
        }

        var sourceRanges = new Dictionary<string, List<(double Start, double End)>>(StringComparer.OrdinalIgnoreCase);
        void TrackRange(string? sid, double s, double e)
        {
            if (string.IsNullOrWhiteSpace(sid)) return;
            if (!sourceRanges.TryGetValue(sid, out var ranges)) sourceRanges[sid] = ranges = [];
            ranges.Add((Math.Max(0, s - 2), e + 2));
        }
        foreach (var job in compositeManifest.Jobs)
        {
            foreach (var seg in job.Segments)
            {
                TrackRange(seg.Anchor.SourceId, seg.Anchor.StartSeconds, seg.Anchor.EndSeconds);
                if (seg.Overlay is not null)
                    TrackRange(seg.Overlay.SourceId, seg.Overlay.StartSeconds, seg.Overlay.EndSeconds);
                if (seg.Overlay2 is not null)
                    TrackRange(seg.Overlay2.SourceId, seg.Overlay2.StartSeconds, seg.Overlay2.EndSeconds);
            }
        }

        var sourcePaths = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var sourceOffsets = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        var sources = manifest.Sources.Count > 0
            ? manifest.Sources
            : string.IsNullOrWhiteSpace(manifest.Source.Url)
                ? []
                : [new ClipperJobSource { SourceId = "source_01", Url = manifest.Source.Url }];
        foreach (var src in sources)
        {
            if (string.IsNullOrWhiteSpace(src.SourceId) || string.IsNullOrWhiteSpace(src.Url)) continue;
            if (!sourceRanges.TryGetValue(src.SourceId, out var ranges)) continue;
            var mergedRanges = ranges.OrderBy(range => range.Start).Aggregate(
                new List<(double Start, double End)>(),
                (merged, range) =>
                {
                    if (merged.Count == 0 || range.Start > merged[^1].End + 30)
                        merged.Add(range);
                    else
                        merged[^1] = (merged[^1].Start, Math.Max(merged[^1].End, range.End));
                    return merged;
                });
            if (mergedRanges.Count == 0) continue;
            foreach (var (dlStart, dlEnd) in mergedRanges)
            {
                var dest = Path.Combine(srcCacheDir, $"{src.SourceId}_{CacheKey(src.Url, dlStart, dlEnd)}.mp4");
                if (!File.Exists(dest) || new FileInfo(dest).Length <= 1024)
                    await ytdlp.DownloadSectionAsync(src.Url, dlStart, dlEnd, dest, srcCacheDir, p => progress.Report(p), ct);
                var rangeKey = $"{src.SourceId}@{dlStart.ToString("0.###", Inv)}-{dlEnd.ToString("0.###", Inv)}";
                sourcePaths[rangeKey] = dest;
                sourceOffsets[rangeKey] = dlStart;
                if (!sourcePaths.ContainsKey(src.SourceId))
                {
                    sourcePaths[src.SourceId] = dest;
                    sourceOffsets[src.SourceId] = dlStart;
                }
            }
        }
        if (sourcePaths.Count == 0 && !string.IsNullOrWhiteSpace(fallbackUrl) && sourceRanges.TryGetValue("source_01", out var fallbackRanges))
        {
            var dlStart = fallbackRanges.Min(range => range.Start);
            var dlEnd = fallbackRanges.Max(range => range.End);
            var dest = Path.Combine(srcCacheDir, $"source_01_{CacheKey(fallbackUrl, dlStart, dlEnd)}.mp4");
            if (!File.Exists(dest) || new FileInfo(dest).Length <= 1024)
                await ytdlp.DownloadSectionAsync(fallbackUrl, dlStart, dlEnd, dest, srcCacheDir, p => progress.Report(p), ct);
            sourcePaths["source_01"] = dest;
            sourceOffsets["source_01"] = dlStart;
        }
        return (sourcePaths, sourceOffsets);
    }

    private static async Task ApplyCompositeIntroAsync(
        string mainClipPath,
        CompositeClipJob compositeJob,
        CompositeJobManifest compositeManifest,
        IReadOnlyDictionary<string, string> sourcePaths,
        IReadOnlyDictionary<string, double> sourceOffsets,
        TtsOptions ttsOptions,
        bool runWhisperAfterConcat,
        string language,
        CaptionStyle style,
        string sequenceRatio,
        string contentAreaRatio,
        RenderPerformanceOptions performance,
        IProgress<JobProgress> progress,
        CancellationToken ct)
    {
        var ffmpeg = ProcessRunner.FindTool("ffmpeg")
            ?? throw new FileNotFoundException("ffmpeg.exe tidak ditemukan.");
        var workDir = Path.Combine(Path.GetTempPath(), "Clipper98", "composite_merge", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(workDir);
        try
        {
            var introPath = Path.Combine(workDir, "intro_composite.mp4");
            var compiler = new CompositeVideoCompiler();
            await compiler.CompileJobAsync(
                compositeManifest, compositeJob, sourcePaths, introPath,
                ttsOptions, skipColdOpening: false, performance, progress, ct, sourceOffsets,
                sequenceRatio: sequenceRatio, contentAreaRatio: contentAreaRatio);

            var mainCopyPath = Path.Combine(workDir, "main_clip.mp4");
            File.Move(mainClipPath, mainCopyPath, overwrite: true);

            var mergedPath = runWhisperAfterConcat ? Path.Combine(workDir, "merged_raw.mp4") : mainClipPath;
            progress.Report(JobProgress.Stage($"[{compositeJob.ClipId}] Menggabungkan Intro Composite + Klip Utama..."));
            var mainProbe = await MediaProbe.ProbeAsync(mainCopyPath, ct);
            var targetFps = mainProbe.FrameRate is > 0 ? Math.Min(60.0, mainProbe.FrameRate.Value) : 30.0;
            var fpsStr = targetFps.ToString("0.###", Inv);
            var highFps = targetFps > 35;
            var videoRate = highFps ? "16M" : "10M";
            var videoBuffer = highFps ? "32M" : "20M";

            var concatArgs = new List<string>
            {
                "-y",
                "-i", introPath,
                "-i", mainCopyPath
            };
            string concatFilter;
            var hasSilentMain = !mainProbe.HasAudio;
            if (hasSilentMain)
            {
                var mainDurStr = Math.Max(0.5, mainProbe.DurationSeconds ?? 5.0).ToString("0.###", Inv);
                concatArgs.AddRange(["-f", "lavfi", "-t", mainDurStr, "-i", "anullsrc=channel_layout=stereo:sample_rate=48000"]);
            }
            concatFilter =
                $"[0:v]scale=1080:1920:force_original_aspect_ratio=decrease,pad=1080:1920:(ow-iw)/2:(oh-ih)/2,setsar=1,fps={fpsStr},format=yuv420p,setpts=PTS-STARTPTS[v0];" +
                $"[1:v]scale=1080:1920:force_original_aspect_ratio=decrease,pad=1080:1920:(ow-iw)/2:(oh-ih)/2,setsar=1,fps={fpsStr},format=yuv420p,setpts=PTS-STARTPTS[v1];" +
                "[0:a]aresample=48000,aformat=channel_layouts=stereo,asetpts=PTS-STARTPTS[a0];" +
                (hasSilentMain
                    ? "[2:a]aformat=channel_layouts=stereo,asetpts=PTS-STARTPTS[a1];"
                    : "[1:a]aformat=channel_layouts=stereo,asetpts=PTS-STARTPTS[a1];") +
                "[v0][a0][v1][a1]concat=n=2:v=1:a=1[vout][aout]";

            concatArgs.AddRange([
                "-filter_complex", concatFilter,
                "-map", "[vout]", "-map", "[aout]",
                "-c:v", "libx264", "-preset", performance.CpuPreset, "-crf", "18", "-maxrate", videoRate, "-bufsize", videoBuffer, "-pix_fmt", "yuv420p",
                "-c:a", "aac", "-b:a", "192k",
                mergedPath
            ]);

            var concatRes = await ProcessRunner.RunAsync(ffmpeg, concatArgs, workDir, null, ct);
            if (concatRes.ExitCode != 0)
                throw new InvalidOperationException("Gagal menggabungkan Intro Composite + Klip Utama: " + concatRes.Tail(8));

            if (runWhisperAfterConcat)
            {
                progress.Report(JobProgress.Stage($"[{compositeJob.ClipId}] Menjalankan Whisper pada video gabungan (Intro + Klip Utama)..."));
                var wavPath = Path.Combine(workDir, "merged_audio.wav");
                await ProcessRunner.RunAsync(ffmpeg, ["-y", "-i", mergedPath, "-vn", "-acodec", "pcm_s16le", "-ar", "16000", "-ac", "1", wavPath], workDir, null, ct);
                var whisper = new WhisperService();
                var cues = await whisper.TranscribeAsync(wavPath, language, workDir, ct);
                var assPath = Path.Combine(workDir, "merged_subs.ass");
                CaptionWriter.WriteAss(assPath, cues, style);
                var escapedAss = assPath.Replace("\\", "/").Replace(":", "\\:");
                var burnRes = await ProcessRunner.RunAsync(ffmpeg,
                    ["-y", "-i", mergedPath, "-vf", $"ass='{escapedAss}'", "-c:v", "libx264", "-preset", performance.CpuPreset, "-crf", "18", "-maxrate", videoRate, "-bufsize", videoBuffer, "-c:a", "copy", mainClipPath],
                    workDir, null, ct);
                if (burnRes.ExitCode != 0)
                    throw new InvalidOperationException("Gagal burn subtitle Tab 1 ke video gabungan: " + burnRes.Tail(8));
            }
        }
        finally
        {
            try { if (Directory.Exists(workDir)) Directory.Delete(workDir, true); } catch { }
        }
    }

    // ================================ legacy --render-cli (used by the GUI subprocess) ================================

    private static async Task<int> LegacyRenderCliAsync(string[] args, CancellationToken ct)
    {
        var jobFile = args.Skip(1).FirstOrDefault(a => !a.StartsWith('-'))
            ?? throw new UsageException("Usage: Clipper98 --render-cli <render-job.json>");
        try
        {
            var json = await File.ReadAllTextAsync(jobFile, ct);
            var request = JsonSerializer.Deserialize<RenderJobRequest>(json)
                ?? throw new InvalidOperationException("The render job is empty or invalid.");
            if (string.IsNullOrWhiteSpace(request.ProgressFile))
                throw new InvalidOperationException("The render job has no progress file.");

            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(request.ProgressFile))!);
            File.WriteAllText(request.ProgressFile, string.Empty, Encoding.UTF8);
            IProgress<JobProgress> progress = new TeeProgress(
                new FileProgress(request.ProgressFile),
                new ConsoleProgress("cli"));
            var thumbnailStyle = request.ThumbnailHookStyle ?? new ThumbnailHookStyle();
            var clip = request.Clip;
            var output = await new ClipPipeline().RenderAsync(
                request.Url,
                new ScanResult { Title = request.Title },
                new ClipCandidate
                {
                    Name = clip.Id,
                    Start = clip.StartSeconds,
                    End = clip.EndSeconds,
                    HeroFrameSeconds = request.HeroFrameSeconds ?? clip.HeroFrameSeconds,
                    ThumbnailHook = request.ThumbnailHook ?? clip.ThumbnailHook ?? clip.Hook,
                    ThumbnailFontName = !string.IsNullOrWhiteSpace(thumbnailStyle.FontName) ? thumbnailStyle.FontName : (!string.IsNullOrWhiteSpace(request.ThumbnailFont) ? request.ThumbnailFont : (!string.IsNullOrWhiteSpace(clip.ThumbnailFont) ? clip.ThumbnailFont : "Anton")),
                    EnableOpeningMotion = request.EnableOpeningMotion,
                    EnableColdOpenVo = request.EnableColdOpenVo,
                    OpeningMotionDurationSeconds = request.OpeningMotionDurationSeconds > 0 ? request.OpeningMotionDurationSeconds : (clip.OpeningMotionDurationSeconds ?? 3.0),
                    OpeningTransitionPreset = !string.IsNullOrWhiteSpace(request.OpeningTransitionPreset) ? request.OpeningTransitionPreset : (clip.OpeningTransitionPreset ?? "smoothleft"),
                    Hook = clip.Hook,
                    Reason = clip.Reason,
                    Caption = clip.Caption,
                    Hashtags = string.Join(" ", clip.Hashtags),
                    YouTubeTitle = !string.IsNullOrWhiteSpace(request.YouTubeTitle) ? request.YouTubeTitle : clip.YouTubeTitle,
                    YouTubeDescription = !string.IsNullOrWhiteSpace(request.YouTubeDescription) ? request.YouTubeDescription : clip.YouTubeDescription,
                    PublishDay = request.Day,
                    PublishSlot = request.Slot,
                    TargetMarket = string.IsNullOrWhiteSpace(request.TargetMarket) ? clip.TargetMarket : request.TargetMarket,
                    MarketLanguage = request.Language,
                    PreserveFullFrame = request.PreserveFullFrame,
                    KeptSegments = request.Segments
                },
                request.CaptionStyle,
                thumbnailStyle,
                request.OutputFolder,
                request.Language,
                request.SubtitleSource,
                request.FramePngPath,
                request.UseSubtitles,
                request.PreserveSourceAspectRatio,
                request.UseNarration,
                request.TtsOptions,
                progress,
                ct,
                request.Performance,
                request.SequenceRatio,
                request.ContentAreaRatio,
                request.YouTubeTitle,
                request.YouTubeDescription,
                request.Day,
                request.Slot,
                string.IsNullOrWhiteSpace(request.TargetMarket) ? clip.TargetMarket : request.TargetMarket,
                request.Language,
                request.SmartCropSensitivity);
            progress.Report(JobProgress.Stage("OUTPUT:" + output));
            return 0;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            try
            {
                var errorFile = "";
                if (File.Exists(jobFile))
                {
                    var request = JsonSerializer.Deserialize<RenderJobRequest>(await File.ReadAllTextAsync(jobFile));
                    errorFile = request?.ProgressFile ?? "";
                }
                if (!string.IsNullOrWhiteSpace(errorFile))
                    new FileProgress(errorFile).Report(JobProgress.Stage("ERROR: " + ex.Message));
            }
            catch { }
            Console.Error.WriteLine("ERROR: " + ex.Message);
            return 1;
        }
    }

    // ================================ accounts & auto-upload (pack v2 Phase 2) ================================

    private sealed class UploadContext : IDisposable
    {
        public required AccountProfile Profile { get; init; }
        public required YouTubeUploadService Uploader { get; init; }
        public required YouTubeService Service { get; init; }
        public object Lock { get; } = new();
        public Dictionary<string, int> Occurrences { get; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, int> Sequence { get; } = new(StringComparer.OrdinalIgnoreCase);
        public List<(string Clip, string VideoId, string Url)> Uploads { get; } = [];

        public void Dispose() => Service.Dispose();
    }

    private static AccountProfile? ResolveAccountProfile(ResolvedRender resolved, string? manifestAccount, string? manifestMarket, bool required)
    {
        var alias = !string.IsNullOrWhiteSpace(resolved.AccountAlias) ? resolved.AccountAlias!.Trim()
            : !string.IsNullOrWhiteSpace(manifestAccount) ? manifestAccount!.Trim()
            : null;
        var profiles = AccountProfileService.Load();
        if (alias is not null)
        {
            var match = profiles.FirstOrDefault(p => p.Alias.Equals(alias, StringComparison.OrdinalIgnoreCase));
            if (match is null)
                throw new InvalidOperationException(
                    $"Account '{alias}' was not found in {AccountProfileService.ProfilesPath}. Run: Clipper98 --add-account --market <US|ID|custom> --alias {alias}");
            if (!match.Enabled)
                throw new InvalidOperationException($"Account '{alias}' exists but is disabled in profiles.json (\"enabled\": false).");
            return match;
        }
        if (!required) return null;

        var market = AccountProfileService.NormalizeMarket(manifestMarket);
        var candidates = profiles.Where(p => p.Enabled
            && (market == "custom" || p.TargetMarket.Equals(market, StringComparison.OrdinalIgnoreCase))).ToList();
        if (candidates.Count == 1) return candidates[0];
        if (candidates.Count == 0)
            throw new InvalidOperationException(
                $"No enabled account profile for market '{(market == "custom" ? "(any)" : market)}' in {AccountProfileService.ProfilesPath}. Run: Clipper98 --add-account --market <US|ID|custom>");
        throw new InvalidOperationException(
            $"Multiple enabled accounts match market '{market}': {string.Join(", ", candidates.Select(p => p.Alias))}. Pass --account <alias>.");
    }

    private static async Task<UploadContext> CreateUploadContextAsync(
        AccountProfile profile, AppSettings settings, IProgress<JobProgress> progress, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(settings.YouTubeClientSecretsJson))
            throw new InvalidOperationException(
                "No OAuth client secrets saved. Run '--add-account' with --client-secrets <client_secret.json> (Desktop app type) once per PC.");

        var uploader = new YouTubeUploadService();
        var tokenFolder = AccountProfileService.TokenFolderFor(profile);
        progress.Report(JobProgress.Stage($"[{profile.Alias}] Signing in silently (saved token, no browser)..."));
        var service = await uploader.ConnectSilentAsync(settings.YouTubeClientSecretsJson, tokenFolder, ct);
        try
        {
            var (channelId, channelTitle) = await uploader.GetActiveChannelAsync(service, ct);
            if (!string.IsNullOrWhiteSpace(profile.ChannelId)
                && !channelId.Equals(profile.ChannelId, StringComparison.OrdinalIgnoreCase))
            {
                service.Dispose();
                throw new InvalidOperationException(
                    $"Channel mismatch for account '{profile.Alias}': profile expects {profile.ChannelId} but the saved login belongs to {channelId} ({channelTitle}). Refusing to upload. Re-run --add-account for this alias.");
            }
            if (string.IsNullOrWhiteSpace(profile.ChannelId) || string.IsNullOrWhiteSpace(profile.ChannelTitle))
            {
                profile.ChannelId = channelId;
                if (string.IsNullOrWhiteSpace(profile.ChannelTitle)) profile.ChannelTitle = channelTitle;
                var profiles = AccountProfileService.Load();
                var index = profiles.FindIndex(p => p.Alias.Equals(profile.Alias, StringComparison.OrdinalIgnoreCase));
                if (index >= 0) profiles[index] = profile; else profiles.Add(profile);
                AccountProfileService.Save(profiles);
            }
            progress.Report(JobProgress.Stage($"[{profile.Alias}] Verified channel {channelTitle} ({channelId})"));
            return new UploadContext { Profile = profile, Uploader = uploader, Service = service };
        }
        catch
        {
            service.Dispose();
            throw;
        }
    }

    private static async Task UploadRenderedAsync(
        ClipSpec spec, string output, UploadContext upload, IProgress<JobProgress> progress,
        AppSettings settings, CancellationToken ct)
    {
        var clip = spec.Clip;
        var title = new[] { clip.YouTubeTitle, clip.Hook, clip.Name }
            .FirstOrDefault(t => !string.IsNullOrWhiteSpace(t))?.Trim() ?? clip.Name;
        if (title.Length > 100)
        {
            progress.Report(JobProgress.Stage($"[{clip.Name}] Title truncated to 100 characters for upload."));
            title = title[..100].Trim();
        }
        var description = !string.IsNullOrWhiteSpace(clip.YouTubeDescription)
            ? clip.YouTubeDescription.Trim()
            : ((clip.Caption ?? string.Empty).Trim()
                + (!string.IsNullOrWhiteSpace(clip.Hashtags) ? "\n\n" + clip.Hashtags.Trim() : string.Empty)).Trim();
        if (description.Length > 5000) description = description[..5000];

        var market = upload.Profile.TargetMarket is "US" or "ID"
            ? upload.Profile.TargetMarket
            : clip.TargetMarket is "US" or "ID" ? clip.TargetMarket
            : spec.Language.StartsWith("en", StringComparison.OrdinalIgnoreCase) ? "US" : "ID";

        var publishAt = ComputePublishAt(clip, market, settings, upload);
        var item = new YouTubeUploadItem
        {
            FilePath = output,
            ClipName = clip.Name,
            Title = title,
            Description = description,
            PublishDay = clip.PublishDay,
            PublishSlot = clip.PublishSlot,
            TargetMarket = market,
            MarketLanguage = spec.Language,
            PublishAt = publishAt
        };

        progress.Report(JobProgress.Stage(
            $"[{clip.Name}] Uploading to '{upload.Profile.ChannelTitle}' ({upload.Profile.Alias}), scheduled {publishAt:yyyy-MM-dd HH:mm} WIB..."));

        var lastMegabytes = -1L;
        var adapter = new Progress<IUploadProgress>(update =>
        {
            var megabytes = update.BytesSent / (1024L * 1024L);
            if (megabytes == lastMegabytes) return;
            lastMegabytes = megabytes;
            progress.Report(JobProgress.Stage($"[{clip.Name}] Upload {megabytes} MiB sent..."));
        });

        var video = await upload.Uploader.UploadScheduledAsync(upload.Service, item, adapter, ct);
        var url = $"https://youtu.be/{video.Id}";
        lock (upload.Lock) upload.Uploads.Add((clip.Name, video.Id ?? string.Empty, url));
        progress.Report(JobProgress.Stage($"[{clip.Name}] Uploaded (scheduled): {url}"));
    }

    private static DateTimeOffset ComputePublishAt(ClipCandidate clip, string market, AppSettings settings, UploadContext upload)
    {
        var slots = ParseSlotStrings(market == "US" ? settings.CustomUsPublishSlots : settings.CustomIdPublishSlots,
            market == "US" ? [new TimeOnly(2, 0), new TimeOnly(7, 0), new TimeOnly(21, 0)] : [new TimeOnly(11, 30), new TimeOnly(16, 30), new TimeOnly(19, 0)]);
        var wibNow = DateTimeOffset.UtcNow + TimeSpan.FromHours(7);
        DateTime date;
        TimeOnly slotTime;
        var explicitDay = TryParsePublishDay(clip.PublishDay, out var dayOfWeek) && clip.PublishSlot > 0;

        lock (upload.Lock)
        {
            if (explicitDay)
            {
                var key = $"{market}|{dayOfWeek}|{clip.PublishSlot}";
                upload.Occurrences.TryGetValue(key, out var occurrence);
                upload.Occurrences[key] = occurrence + 1;
                var daysAhead = ((int)dayOfWeek - (int)wibNow.DayOfWeek + 7) % 7;
                date = wibNow.Date.AddDays(daysAhead + occurrence * 7);
                slotTime = SlotTimeFor(market, clip.PublishSlot, slots, settings, out var extraDays);
                date = date.AddDays(extraDays);
            }
            else
            {
                upload.Sequence.TryGetValue(market, out var sequence);
                upload.Sequence[market] = sequence + 1;
                date = wibNow.Date.AddDays(sequence / slots.Count);
                slotTime = slots[sequence % slots.Count];
            }
        }

        var publishAt = new DateTimeOffset(DateTime.SpecifyKind(date.Add(slotTime.ToTimeSpan()), DateTimeKind.Unspecified), TimeSpan.FromHours(7));
        if (publishAt <= wibNow)
            publishAt = publishAt.AddDays(explicitDay ? 7 : 1);
        return publishAt;
    }

    private static TimeOnly SlotTimeFor(string market, int slot, List<TimeOnly> slots, AppSettings settings, out int extraDays)
    {
        extraDays = 0;
        if (slot <= slots.Count) return slots[slot - 1];
        var interval = Math.Clamp(settings.AdditionalSlotIntervalHours, 1, 24);
        var shifted = slots[^1].AddHours((slot - slots.Count) * interval);
        extraDays = shifted.Hour < slots[^1].Hour ? 1 : 0;
        return shifted;
    }

    private static List<TimeOnly> ParseSlotStrings(IEnumerable<string>? values, TimeOnly[] defaults)
    {
        var parsed = (values ?? [])
            .Select(v => TimeOnly.TryParse(v?.Trim(), Inv, out var t) ? t : (TimeOnly?)null)
            .Where(t => t.HasValue)
            .Select(t => t!.Value)
            .Distinct()
            .OrderBy(t => t)
            .ToList();
        return parsed.Count > 0 ? parsed : defaults.ToList();
    }

    private static bool TryParsePublishDay(string? dayName, out DayOfWeek day)
    {
        day = (dayName ?? string.Empty).Trim().ToLowerInvariant() switch
        {
            "senin" or "monday" => DayOfWeek.Monday,
            "selasa" or "tuesday" => DayOfWeek.Tuesday,
            "rabu" or "wednesday" => DayOfWeek.Wednesday,
            "kamis" or "thursday" => DayOfWeek.Thursday,
            "jumat" or "jum'at" or "friday" => DayOfWeek.Friday,
            "sabtu" or "saturday" => DayOfWeek.Saturday,
            "minggu" or "sunday" => DayOfWeek.Sunday,
            _ => (DayOfWeek)(-1)
        };
        return (int)day >= 0;
    }

    private static async Task<int> AddAccountCommandAsync(string[] args, CancellationToken ct)
    {
        var opts = Opts.Parse(args, allowPositional: false);
        var marketRaw = opts.Get("market") ?? "custom";
        if (marketRaw.Trim().ToLowerInvariant() is not ("us" or "id" or "custom"))
            throw new UsageException($"--market expects US, ID or custom, got '{marketRaw}'.");

        var settings = SettingsStore.Load();
        if (opts.Get("client-secrets") is { } secretsPath)
        {
            var full = Path.GetFullPath(secretsPath);
            if (!File.Exists(full)) throw new UsageException($"Client secrets file not found: {secretsPath}");
            var json = await File.ReadAllTextAsync(full, ct);
            AccountProfileService.ValidateClientSecrets(json);
            settings.YouTubeClientSecretsJson = json;
            SettingsStore.Save(settings);
        }
        if (string.IsNullOrWhiteSpace(settings.YouTubeClientSecretsJson))
            throw new InvalidOperationException(
                "No OAuth client secrets saved. Pass --client-secrets <client_secret.json> (Desktop app type, YouTube Data API v3 enabled) or connect once in the GUI Publisher tab.");

        string? browserPath = null;
        if (opts.Get("browser") is { } browserArg)
        {
            if (File.Exists(browserArg)) browserPath = Path.GetFullPath(browserArg);
            else
            {
                var match = YouTubeUploadService.DetectInstalledBrowsers()
                    .FirstOrDefault(b => b.Name.Contains(browserArg.Trim(), StringComparison.OrdinalIgnoreCase));
                if (match is null) throw new UsageException($"Browser '{browserArg}' not found. Installed: {string.Join(", ", YouTubeUploadService.DetectInstalledBrowsers().Select(b => b.Name))}");
                browserPath = match.ExecutablePath;
            }
        }

        var jsonOut = opts.Has("json");
        IProgress<JobProgress> progress = new ConsoleProgress("account", jsonOut, quiet: false);
        var profile = await AccountProfileService.AddAccountAsync(
            opts.Get("alias"), marketRaw, opts.Get("skill"), settings.YouTubeClientSecretsJson, browserPath, progress, ct);

        settings.ActiveAccountAlias = profile.Alias;
        SettingsStore.Save(settings);

        if (jsonOut)
        {
            Console.Out.WriteLine(JsonSerializer.Serialize(new
            {
                type = "account",
                alias = profile.Alias,
                target_market = profile.TargetMarket,
                channel_title = profile.ChannelTitle,
                channel_id = profile.ChannelId,
                token_dir = profile.TokenDir,
                blacklist_tab = profile.BlacklistTab,
                spreadsheet_id = profile.SpreadsheetId,
                skill_path = profile.SkillPath,
                enabled = profile.Enabled
            }));
        }
        else
        {
            Console.Out.WriteLine($"Account saved: {profile.Alias} -> {profile.ChannelTitle} ({profile.ChannelId}) [{profile.TargetMarket}]");
            Console.Out.WriteLine($"Profiles: {AccountProfileService.ProfilesPath}");
            Console.Out.WriteLine($"Tokens  : {AccountProfileService.TokenFolderFor(profile)}");
        }
        return 0;
    }

    private static Task<int> AccountsListAsync(string[] args, CancellationToken ct)
    {
        _ = ct;
        var opts = Opts.Parse(args);
        var profiles = AccountProfileService.Load();
        if (opts.Has("json"))
        {
            Console.Out.WriteLine(JsonSerializer.Serialize(new
            {
                type = "accounts",
                profiles_path = AccountProfileService.ProfilesPath,
                profiles = profiles.Select(p => new
                {
                    alias = p.Alias,
                    target_market = p.TargetMarket,
                    channel_title = p.ChannelTitle,
                    channel_id = p.ChannelId,
                    token_dir = p.TokenDir,
                    token_dir_exists = Directory.Exists(AccountProfileService.TokenFolderFor(p)),
                    blacklist_tab = p.BlacklistTab,
                    spreadsheet_id = p.SpreadsheetId,
                    skill_path = p.SkillPath,
                    enabled = p.Enabled
                }).ToList()
            }));
            return Task.FromResult(0);
        }

        Console.Out.WriteLine($"Profiles: {AccountProfileService.ProfilesPath}");
        if (profiles.Count == 0)
        {
            Console.Out.WriteLine("No accounts yet. Add one with: Clipper98 --add-account --market <US|ID|custom> [--alias <name>] [--client-secrets <json>]");
            return Task.FromResult(0);
        }
        var width = profiles.Max(p => p.Alias.Length);
        foreach (var p in profiles)
        {
            Console.Out.WriteLine($"{p.Alias.PadRight(width)}  [{(p.Enabled ? "enabled " : "DISABLED")}] market={p.TargetMarket} channel=\"{p.ChannelTitle}\" id={p.ChannelId} skill={p.SkillPath} tokens={(Directory.Exists(AccountProfileService.TokenFolderFor(p)) ? "present" : "MISSING")}");
        }
        return Task.FromResult(0);
    }

    // ================================ clear cache (app's own TempCacheService, same as GUI Setup button) ================================

    private static Task<int> ClearCacheAsync(string[] args, CancellationToken ct)
    {
        _ = ct;
        var opts = Opts.Parse(args, allowPositional: false);
        var before = TempCacheService.GetSummary();
        var result = TempCacheService.Clear();
        var after = TempCacheService.GetSummary();
        if (opts.Has("json"))
        {
            Console.Out.WriteLine(JsonSerializer.Serialize(new
            {
                type = "clear-cache",
                beforeBytes = before.Bytes,
                beforeFiles = before.Files,
                removedBytes = result.RemovedBytes,
                removedFiles = result.RemovedFiles,
                removedFolders = result.RemovedFolders,
                skippedFolders = result.SkippedFolders,
                remainingBytes = after.Bytes,
                remainingFiles = after.Files
            }));
        }
        else
        {
            Console.Out.WriteLine($"Cache before : {before.FormattedSize} ({before.Files} files, {before.Folders} folders)");
            Console.Out.WriteLine($"Removed      : {result.RemovedBytes / 1024d / 1024 / 1024:0.00} GiB ({result.RemovedFiles} files, {result.RemovedFolders} folders)");
            if (result.SkippedFolders > 0)
                Console.Out.WriteLine($"Skipped      : {result.SkippedFolders} folder(s) locked by an active job");
            Console.Out.WriteLine($"Remaining    : {after.FormattedSize} ({after.Files} files)");
        }
        return Task.FromResult(0);
    }

    // ================================ probe ================================

    private static async Task<int> ProbeAsync(Opts opts, CancellationToken ct)
    {
        var target = opts.Positional.FirstOrDefault() ?? opts.Get("url")
            ?? throw new UsageException("Usage: Clipper98 probe <youtube-url|local-file> [--json]");
        var json = opts.Has("json");
        if (File.Exists(target))
        {
            var full = Path.GetFullPath(target);
            var probe = await MediaProbe.ProbeAsync(full, ct);
            if (json)
            {
                Console.Out.WriteLine(JsonSerializer.Serialize(new
                {
                    type = "probe",
                    path = full,
                    durationSeconds = probe.DurationSeconds,
                    hasAudio = probe.HasAudio,
                    frameRate = probe.FrameRate
                }));
            }
            else
            {
                Console.Out.WriteLine($"File    : {full}");
                Console.Out.WriteLine(probe.DurationSeconds is { } dur
                    ? $"Duration: {TimeSpan.FromSeconds(dur)} ({dur.ToString("0.###", Inv)}s)"
                    : "Duration: ?");
                Console.Out.WriteLine($"Audio   : {(probe.HasAudio ? "yes" : "no")}");
                Console.Out.WriteLine($"Frame rate: {(probe.FrameRate is { } fps ? fps.ToString("0.##", Inv) + " fps" : "?")}");
            }
            return 0;
        }

        var info = await new YtDlpService().GetInfoAsync(target, ct);
        if (json)
        {
            Console.Out.WriteLine(JsonSerializer.Serialize(new
            {
                type = "probe",
                url = target,
                title = info.Title,
                durationSeconds = info.Duration
            }));
        }
        else
        {
            Console.Out.WriteLine($"URL     : {target}");
            Console.Out.WriteLine($"Title   : {info.Title}");
            Console.Out.WriteLine($"Duration: {TimeSpan.FromSeconds(info.Duration)} ({info.Duration:0.###}s)");
        }
        return 0;
    }

    // ================================ doctor & setup ================================

    private sealed record DoctorCheck(string Name, string Status, string Detail, bool Critical);

    private static async Task<string?> ProbeVersionAsync(string exe, string[] args, CancellationToken ct)
    {
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(10));
            var result = await ProcessRunner.RunAsync(exe, args, null, null, timeout.Token);
            var text = (result.Output + " " + result.Error).Trim();
            return text.Length == 0 ? null : text.Split('\n', '\r', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.Trim();
        }
        catch { return null; }
    }

    private static List<(string Name, Func<Task<DoctorCheck>> Run)> DoctorChecks() =>
    [
        ("ffmpeg.exe", async () =>
        {
            var path = ProcessRunner.FindTool("ffmpeg");
            if (path is null) return new DoctorCheck("ffmpeg.exe", "missing", "not found (tools\\ffmpeg.exe or PATH) - run: setup", true);
            var version = await ProbeVersionAsync(path, ["-version"], CancellationToken.None);
            return new DoctorCheck("ffmpeg.exe", "ok", $"{path} - {version}", true);
        }),
        ("ffprobe.exe", async () =>
        {
            var path = ProcessRunner.FindTool("ffprobe");
            if (path is null) return new DoctorCheck("ffprobe.exe", "missing", "not found next to ffmpeg (optional, used by some probes)", false);
            return new DoctorCheck("ffprobe.exe", "ok", path, false);
        }),
        ("yt-dlp.exe", async () =>
        {
            var path = ProcessRunner.FindTool("yt-dlp");
            if (path is null) return new DoctorCheck("yt-dlp.exe", "missing", "not found - run: setup", true);
            var version = await ProbeVersionAsync(path, ["--version"], CancellationToken.None);
            return new DoctorCheck("yt-dlp.exe", "ok", $"{path} - {version}", true);
        }),
        ("Node.js (YouTube challenge)", async () =>
        {
            var path = ProcessRunner.FindTool("node") ?? ProcessRunner.FindCommand("node");
            if (path is null) return new DoctorCheck("Node.js (YouTube challenge)", "missing", "not found - run: setup --all (or install Node.js)", false);
            var version = await ProbeVersionAsync(path, ["--version"], CancellationToken.None);
            return new DoctorCheck("Node.js (YouTube challenge)", "ok", $"{path} - {version}", false);
        }),
        ("whisper-cli.exe", async () =>
        {
            var path = ProcessRunner.FindTool("whisper-cli");
            if (path is null) return new DoctorCheck("whisper-cli.exe", "missing", "not found - run: setup", true);
            return new DoctorCheck("whisper-cli.exe", "ok", path, true);
        }),
        ("Whisper large-v3-turbo model", async () =>
        {
            var model = Path.Combine(AppContext.BaseDirectory, "tools", "models", "ggml-large-v3-turbo.bin");
            if (!File.Exists(model)) return new DoctorCheck("Whisper large-v3-turbo model", "missing", model + " - run: setup (~1.5 GiB)", true);
            var size = new FileInfo(model).Length / (1024d * 1024 * 1024);
            return new DoctorCheck("Whisper large-v3-turbo model", "ok", $"{model} ({size:0.00} GiB)", true);
        }),
        (ComponentDownloadService.YuNetComponent, async () =>
        {
            var ok = ComponentDownloadService.IsSmartCropModelPresent(ComponentDownloadService.YuNetComponent);
            return new DoctorCheck(ComponentDownloadService.YuNetComponent, ok ? "ok" : "missing",
                ok ? "present" : "optional - smart crop falls back to faces/full frame - run: setup --all", false);
        }),
        (ComponentDownloadService.ObjectModelComponent, async () =>
        {
            var ok = ComponentDownloadService.IsSmartCropModelPresent(ComponentDownloadService.ObjectModelComponent);
            return new DoctorCheck(ComponentDownloadService.ObjectModelComponent, ok ? "ok" : "missing",
                ok ? "present" : "optional - person/vehicle detection only - run: setup --all", false);
        }),
        ("Subtitle fonts (tools\\fonts)", async () =>
        {
            var dir = Path.Combine(AppContext.BaseDirectory, "tools", "fonts");
            var count = Directory.Exists(dir)
                ? Directory.EnumerateFiles(dir, "*.*", SearchOption.AllDirectories)
                    .Count(f => f.EndsWith(".ttf", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".otf", StringComparison.OrdinalIgnoreCase))
                : 0;
            return new DoctorCheck("Subtitle fonts (tools\\fonts)", count > 0 ? "ok" : "missing",
                count > 0 ? $"{count} font file(s)" : "no bundled fonts - system fonts are used as fallback", false);
        }),
        ("OpenCV native runtime", async () =>
        {
            var beside = Path.Combine(AppContext.BaseDirectory, "OpenCvSharpExtern.dll");
            var runtimes = Path.Combine(AppContext.BaseDirectory, "runtimes", "win-x64", "native", "OpenCvSharpExtern.dll");
            var ok = File.Exists(beside) || File.Exists(runtimes);
            return new DoctorCheck("OpenCV native runtime", ok ? "ok" : "missing", ok ? "present" : "smart crop face detection needs the published native DLL", false);
        }),
        (TtsService.AnimatedComponentName, async () =>
        {
            var ok = TtsService.IsAnimatedEnvironmentReady();
            return new DoctorCheck(TtsService.AnimatedComponentName, ok ? "ok" : "missing",
                ok ? "ready" : "optional - only for the 'animated' command - run: setup --animated", false);
        })
    ];

    private static async Task<List<DoctorCheck>> RunDoctorChecksAsync(CancellationToken ct)
    {
        var results = new List<DoctorCheck>();
        foreach (var (_, run) in DoctorChecks())
        {
            ct.ThrowIfCancellationRequested();
            results.Add(await run());
        }
        return results;
    }

    private static int PrintDoctor(List<DoctorCheck> checks, bool json)
    {
        var criticalMissing = checks.Count(c => c.Critical && c.Status != "ok");
        if (json)
        {
            Console.Out.WriteLine(JsonSerializer.Serialize(new
            {
                type = "doctor",
                ok = criticalMissing == 0,
                checks = checks.Select(c => new { name = c.Name, status = c.Status, detail = c.Detail, critical = c.Critical })
            }));
        }
        else
        {
            Console.Out.WriteLine("Clipper98 environment check");
            Console.Out.WriteLine($".NET runtime : {Environment.Version} ({System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription})");
            var nameWidth = checks.Max(c => c.Name.Length);
            foreach (var check in checks)
            {
                var marker = check.Status == "ok" ? "OK     " : check.Critical ? "MISSING" : "missing";
                Console.Out.WriteLine($"{check.Name.PadRight(nameWidth)}  {marker}  {check.Detail}");
            }
            Console.Out.WriteLine(criticalMissing == 0
                ? "Result: all required components are ready."
                : $"Result: {criticalMissing} required component(s) missing. Run: Clipper98 setup");
        }
        return criticalMissing == 0 ? 0 : 1;
    }

    private static async Task<int> DoctorAsync(Opts opts, CancellationToken ct)
    {
        var checks = await RunDoctorChecksAsync(ct);
        return PrintDoctor(checks, opts.Has("json"));
    }

    private static async Task<int> SetupAsync(Opts opts, CancellationToken ct)
    {
        var components = new List<string>();
        if (opts.Get("components") is { } raw)
        {
            components = raw.Split(';', ',').Select(s => s.Trim()).Where(s => s.Length > 0).ToList();
        }
        else if (opts.Has("all"))
        {
            components =
            [
                "yt-dlp.exe", "Node.js for YouTube", "ffmpeg.exe", "whisper-cli.exe",
                "Whisper Large-v3-Turbo",
                ComponentDownloadService.YuNetComponent, ComponentDownloadService.ObjectModelComponent,
                TtsService.AnimatedComponentName
            ];
        }
        else if (opts.Has("tools-only"))
        {
            components = ["yt-dlp.exe", "Node.js for YouTube", "ffmpeg.exe", "whisper-cli.exe"];
        }
        else
        {
            components = ["yt-dlp.exe", "ffmpeg.exe", "whisper-cli.exe"];
            if (!opts.Has("no-model") || opts.Has("with-model")) components.Add("Whisper Large-v3-Turbo");
        }
        if (opts.Has("animated") && !components.Contains(TtsService.AnimatedComponentName))
            components.Add(TtsService.AnimatedComponentName);

        var progress = new Progress<ComponentDownloadProgress>(update =>
        {
            Console.Out.WriteLine($"[{update.Component}] {update.Detail}");
        });

        Console.Out.WriteLine("Downloading missing components into: " + AppContext.BaseDirectory);
        await new ComponentDownloadService().DownloadMissingAsync(components, progress, ct);
        Console.Out.WriteLine();
        var checks = await RunDoctorChecksAsync(ct);
        return PrintDoctor(checks, json: false);
    }

    // ================================ animated ================================

    private static async Task<int> AnimatedCommandAsync(string[] args, CancellationToken ct)
    {
        var opts = Opts.Parse(args);
        if (opts.Has("help"))
        {
            Console.Out.WriteLine(HelpFor("animated"));
            return 0;
        }
        var jobPath = opts.Positional.FirstOrDefault() ?? opts.Get("job")
            ?? throw new UsageException("Usage: Clipper98 animated <job.py> [--outdir <folder>] [--voice <edge-voice>] [--only 1,3] [--list]");
        var fullJob = Path.GetFullPath(jobPath);
        if (!File.Exists(fullJob)) throw new UsageException($"Animated job not found: {jobPath}");

        var animatedSettings = AnimatedSettings.Load();
        var voice = opts.Get("voice") ?? animatedSettings.Voice;
        var items = AnimatedJobScript.Load(fullJob, voice);

        List<int>? only = null;
        if (opts.Get("only") is { } onlyRaw)
        {
            only = [];
            foreach (var piece in onlyRaw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                if (!int.TryParse(piece, out var number)) throw new UsageException($"--only expects video numbers, got '{piece}'.");
                only.Add(number);
            }
            var unknown = only.Except(items.Select(i => i.Number)).ToList();
            if (unknown.Count > 0)
                throw new UsageException($"--only references unknown video number(s): {string.Join(", ", unknown)}. Job has {items.Count} video(s).");
        }

        if (opts.Has("list") || opts.Has("dry-run"))
        {
            Console.Out.WriteLine($"Animated job: {fullJob} ({items.Count} video(s), default voice {voice})");
            foreach (var item in items)
            {
                var mark = only is null || only.Contains(item.Number) ? " " : "~";
                Console.Out.WriteLine($" {mark}{item.Number,2}. {item.Title}  ({item.BeatCount} beats, voice {item.Voice})");
            }
            return 0;
        }

        var engine = Path.Combine(AppContext.BaseDirectory, "animated", "animated_engine.py");
        if (!File.Exists(engine))
            throw new InvalidOperationException("animated_engine.py was not found next to Clipper98.exe (animated folder). Rebuild with scripts\\Build-Clipper98.ps1.");

        var output = Path.GetFullPath(opts.Get("outdir", "output-dir", "out") ?? animatedSettings.OutputFolder);
        Directory.CreateDirectory(output);
        var selected = only is null ? items : items.Where(i => only.Contains(i.Number)).ToList();
        if (selected.Count == 0) throw new UsageException("No videos selected to render.");

        var progress = new ConsoleProgress("animated", opts.Has("json"), opts.Has("quiet"));
        Console.Out.WriteLine($"Preparing Python, Edge-TTS and Playwright (first run downloads components)...");
        var python = await new TtsService().EnsureAnimatedPythonAsync(progress, ct);

        var engineArgs = new List<string>
        {
            "-X", "utf8", "-u", engine, fullJob,
            "--outdir", output,
            "--default-voice", voice
        };
        if (opts.Get("watermark") is { } watermark && watermark.Length > 0)
            engineArgs.AddRange(["--watermark", watermark]);
        if (only is not null)
            engineArgs.AddRange(["--only", string.Join(',', only)]);

        var doneCount = 0;
        var failedCount = 0;
        var outputs = new List<string>();

        Console.Out.WriteLine($"Rendering {selected.Count} animated video(s) -> {output}");
        var result = await ProcessRunner.RunAsync(
            python, engineArgs, Path.GetDirectoryName(engine),
            line => HandleAnimatedLine(line, progress),
            ct, priority: ProcessPriorityClass.Normal);

        void HandleAnimatedLine(string line, IProgress<JobProgress> report)
        {
            if (string.IsNullOrWhiteSpace(line)) return;
            if (!line.StartsWith("@@", StringComparison.Ordinal))
            {
                report.Report(JobProgress.Stage(line.TrimEnd()));
                return;
            }
            var parts = line.TrimEnd().Split('|');
            switch (parts[0])
            {
                case "@@STAGE" when parts.Length > 1:
                    report.Report(JobProgress.Stage(parts[1]));
                    break;
                case "@@PROGRESS" when parts.Length > 2:
                    report.Report(JobProgress.Stage(parts[2]));
                    break;
                case "@@VIDEO" when parts.Length > 2:
                    if (parts[2] == "done" && parts.Length > 3)
                    {
                        doneCount++;
                        outputs.Add(parts[3]);
                        report.Report(JobProgress.Stage($"Video {parts[1]} done: {parts[3]}"));
                    }
                    else if (parts[2] == "failed")
                    {
                        failedCount++;
                        report.Report(JobProgress.Stage($"Video {parts[1]} failed: {(parts.Length > 3 ? parts[3] : "")}"));
                    }
                    break;
                default:
                    report.Report(JobProgress.Stage(line.TrimEnd()));
                    break;
            }
        }

        try
        {
            foreach (var partial in Directory.EnumerateFiles(output, "*.partial.mp4")) File.Delete(partial);
        }
        catch { /* file masih dipakai atau folder hilang */ }

        var success = result.ExitCode is 0 or 3 && failedCount == 0 && doneCount >= selected.Count;
        if (opts.Has("json"))
        {
            Console.Out.WriteLine(JsonSerializer.Serialize(new
            {
                type = "result",
                ok = success,
                outputs,
                failures = failedCount == 0 ? Array.Empty<string>() : new[] { $"{failedCount} video(s) failed" }
            }));
        }
        else
        {
            Console.Out.WriteLine(success
                ? $"Animated render finished: {doneCount} video(s). Metadata: {Path.Combine(output, "METADATA_KONTEN.md")}"
                : $"Animated render finished with errors: {doneCount} done, {failedCount} failed (engine exit code {result.ExitCode}). {result.Tail(4)}");
        }
        return success ? 0 : 1;
    }

    // ================================ help ================================

    private const string FullHelp = """
        Clipper98 - YouTube clip renderer (GUI + CLI)

        With no arguments the GUI window opens. With arguments the app runs as a CLI:
        progress is printed to stdout, errors to stderr, exit code 0 = OK, 1 = failure, 2 = usage error.

        COMMANDS
          Clipper98 gui                                   Open the GUI window
          Clipper98 render <url|file> [options]           Render one clip
          Clipper98 render --manifest <job.py> [options]  Render a CLIPPER_JOB manifest
          Clipper98 manifest <job.py> [options]           Same as render --manifest
          Clipper98 animated <job.py> [options]           Render an Animated (VIDEOS) job
          Clipper98 --add-account --market <US|ID|custom> [--alias <name>] [--skill <folder>] [--client-secrets <json>]
          Clipper98 accounts [--json]                     List saved account profiles
          Clipper98 clear-cache [--json]                  Clear app temp+cache via TempCacheService (same as GUI Setup)
          Clipper98 --headless --manifest <job.py> [--account <alias>] [--auto-upload] [--dry-run]
          Clipper98 probe <url|file> [--json]             Show title/duration (no download)
          Clipper98 doctor [--json]                       Check tools & models next to the exe
          Clipper98 setup [options]                       Download missing tools/models
          Clipper98 --version                             Print version
          Clipper98 --render-cli <render-job.json>        Internal job format (used by the GUI)

        RENDER (single video / local file)
          --start <sec|mm:ss>    Clip start (default 0)
          --end <sec|mm:ss>      Clip end (required for URLs; local files default to the end)
          --segments <a-b,c-d>   Keep-segments (condense style), e.g. 10-25,40-61
          --title <text>         Title used for the file name / metadata
          --name <id>            Clip id (default clip_01)
          --hook <text>          Hook text stored in metadata

        RENDER (manifest)
          --only <clip_01,...>   Render only these clip ids
          --include-unselected   Render every clip, not only selected ones
          --dry-run              Print the render plan and exit (no download/render)

        SHARED RENDER OPTIONS
          --output-dir <folder>  Output folder (default: saved GUI setting)
          --lang <id|en>         Subtitle/TTS language (default: manifest source, then GUI setting)
          --no-subtitles         Render without burned subtitles
          --subtitles            Force subtitles on
          --subtitle-source <whisper|auto>  Default whisper (local transcription, no YouTube captions)
          --narration            Condense only: Edge-TTS/Fish voice-over from segment narration
          --no-narration         Turn narration off
          --tts-provider <edge|fish>        Default edge (free, no key)
          --tts-voice <voice>    e.g. id-ID-ArdiNeural, en-US-GuyNeural
          --tts-rate <int>       TTS rate percent
          --ratio <9:16|16:9|4:5|1:1|source>  Output canvas (source = keep aspect)
          --content-ratio <9:16|4:5|16:9>     Max smart-crop ratio
          --no-smart-crop        Keep the full frame (no smart crop)
          --sensitivity <strict|balanced|aggressive>
          --frame <png>          PNG frame overlay (short clips)
          --intro-mode <auto|composite|none>  Composite intro handling (default auto)
          --no-intro-subtitles   Do not re-transcribe/burn subtitles over composite intros
          --parallel <n>         Clips rendered at the same time (default 1)
          --threads <n>          FFmpeg threads per render
          --cpu-preset <name>    x264 preset (default from settings, veryfast)
          --json                 Progress and result as JSON lines on stdout
          --quiet                Suppress progress lines

        SUBTITLE STYLE
          --preset <name>        box | word | pink | builtin:0-7 | none | <saved preset name>
          --font <family> --font-size <px> --text-color <color> --highlight-color <color>
          --highlight-mode <box|color|none> --text-case <uppercase|sentence|lowercase>
          --position-y <px> --max-lines <n> --outline <n> --bold / --no-bold

        SETUP
          Clipper98 setup                 yt-dlp + ffmpeg + whisper-cli + Whisper model (~1.5 GiB)
          Clipper98 setup --tools-only    Tools only, no model downloads
          Clipper98 setup --all           Everything, incl. Node.js and smart-crop models
          Clipper98 setup --animated      Also prepare the Animated Python environment

        ANIMATED
          --outdir <folder> --voice <edge-voice> --watermark <text>
          --only <1,3>        Render only these video numbers
          --list              List the job videos and exit

        EXAMPLES
          Clipper98 render https://youtu.be/xxxx --start 1:20 --end 1:55 --output-dir C:\Clips
          Clipper98 render --manifest job.py --only clip_01,clip_03 --no-subtitles
          Clipper98 render --manifest job.py --dry-run
          Clipper98 render C:\Video\source.mp4 --segments 10-30,45-70 --preset word --lang en
          Clipper98 animated job_animated.py --outdir C:\Clips\Animated --list
          Clipper98 doctor --json
        """;

    private static string HelpFor(string topic)
    {
        var key = topic.Trim().ToLowerInvariant();
        return key switch
        {
            "render" or "manifest" => """
                render - render one clip or a CLIPPER_JOB manifest

                Usage:
                  Clipper98 render <youtube-url|local-file> --start <s> --end <s> [options]
                  Clipper98 render --manifest <job.py> [options]
                  Clipper98 manifest <job.py> [options]

                Times accept seconds, mm:ss or hh:mm:ss. --segments takes a-b,c-d ranges
                and switches to condense behaviour (segments are joined in source order).
                Defaults come from the saved GUI settings (output folder, subtitle preset,
                ratios, TTS); every default can be overridden with the flags shown by
                'Clipper98 help'. Subtitles are transcribed locally with Whisper by default.
                Use --dry-run to print the plan without downloading or rendering.
                Exit codes: 0 = all clips rendered, 1 = a clip failed, 2 = bad arguments.
                """,
            "animated" => """
                animated - render a VIDEOS = [...] job with the Python engine

                Usage:
                  Clipper98 animated <job.py> [--outdir <folder>] [--voice <edge-voice>]
                                  [--watermark <text>] [--only <1,3>] [--list] [--json]

                The first run downloads the isolated Python environment (Edge-TTS,
                Playwright/Chromium). --list prints the videos in the job and exits.
                """,
            "accounts" or "--add-account" or "headless" => """
                accounts / --add-account / --headless - multi-account profiles (pack v2)

                Usage:
                  Clipper98 --add-account --market <US|ID|custom> [--alias <name>] [--skill <folder|name>]
                                  [--client-secrets <client_secret.json>] [--browser <name|path>] [--json]
                  Clipper98 accounts [--json]
                  Clipper98 --headless --manifest <job.py> [--account <alias>] [--auto-upload] [--dry-run]

                --add-account opens the browser OAuth consent once, reads the channel, and saves
                accounts/profiles.json + isolated tokens under accounts/<alias>/. Headless runs
                re-login silently from the saved refresh token; --auto-upload verifies the
                signed-in channel_id against the profile before uploading scheduled videos.
                Account routing: --account > manifest "account" > the single enabled profile
                for the manifest market. Autonomous research/upload scripts live at the repo
                root: auto_research.py, run_autonomous.py/.bat, Register-AutonomousTask.ps1.
                """,
            "doctor" => """
                doctor - check the tools and models next to Clipper98.exe

                Usage: Clipper98 doctor [--json]
                Exit code 1 when a required component (ffmpeg, yt-dlp, whisper-cli,
                Whisper model) is missing. Fix with: Clipper98 setup
                """,
            "setup" => """
                setup - download missing tools and models into the tools folder

                Usage:
                  Clipper98 setup [--tools-only | --all] [--animated] [--json]
                  Clipper98 setup --components "yt-dlp.exe;ffmpeg.exe"

                Default downloads yt-dlp, ffmpeg, whisper-cli and the Whisper
                large-v3-turbo model (~1.5 GiB). --all also downloads Node.js and the
                smart-crop models (Face detection YuNet, RF-DETR object model).
                """,
            "probe" or "info" => """
                probe - print a video's title and duration without downloading media

                Usage: Clipper98 probe <youtube-url|local-file> [--json]
                """,
            _ => FullHelp
        };
    }
}
