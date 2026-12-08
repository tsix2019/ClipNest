using ClipNest.Core.Ai;
using ClipNest.Core.Capture;
using ClipNest.Platform;
using ClipNest.Platform.Ai;
using ClipNest.Platform.Capture;

namespace ClipNest.App.Ai;

/// <summary>
/// AI features over the user's own OpenAI-compatible endpoint: asking about a screenshot (chat window) and
/// translating it in place (pin), the latter also through a machine translation service with the user's own key.
/// Nothing is sent before the user has agreed once (per service).
/// </summary>
internal sealed class AiService : IDisposable
{
    private const int AskId = 1001;
    private const int TranslateId = 1002;
    private const int ReportId = 1003;

    private readonly AppHost _host;

    public AiService(AppHost host)
    {
        _host = host;
        host.Pins.MenuExtensions.Add((AskId, "Pin_AskAi", pin => Ask(pin.Current, pin.Lines), () => IsConfigured));
        host.Pins.MenuExtensions.Add((TranslateId, "Pin_Translate", pin => _ = TranslateAsync(pin.Current, default, pin), () => IsTranslationConfigured));
        // Policy 11.16: only pins whose translation came from a generative AI model get "Report content".
        host.Pins.PinMenuExtensions.Add((ReportId, "Ai_ReportContent", _ => host.ReportAiContent("AI translation"), pin => pin.AlternateIsAiGenerated));
    }

    public AiClient Client { get; } = new();

    public AiEndpoint Endpoint => new(_host.Settings.AiBaseUrl.Trim(), SecretStore.Unprotect(_host.Settings.AiKey), _host.Settings.AiModel.Trim());

    public bool IsConfigured => _host.Settings.AiBaseUrl.Length > 0 && Endpoint.IsComplete;

    public bool Vision => _host.Settings.AiVision;

    /// <summary>Models fetched from the service (may be empty).</summary>
    public IReadOnlyList<string> Models => _host.Settings.AiModels;

    /// <summary>Makes <paramref name="model"/> the default (switched in the chat window).</summary>
    public void RememberModel(string model)
    {
        if (_host.Settings.AiModel == model) return;
        _host.Settings.AiModel = model;
        _host.SaveSettings();
    }

    /// <summary>Fetches the service's model list into the settings; returns it (empty when the service has none).</summary>
    public async Task<List<string>> RefreshModelsAsync(CancellationToken ct)
    {
        var models = await Client.ListModelsAsync(Endpoint, ct);
        if (models.Count > 0)
        {
            _host.Settings.AiModels = models;
            _host.SaveSettings();
        }
        return models;
    }

    /// <summary>Asks once whether data may go to the configured service (<paramref name="forQuestions"/>: the launcher's typed questions, not screenshots).</summary>
    public bool EnsureConsent(nint owner, bool forQuestions = false)
    {
        if (_host.Settings.AiConsent) return true;
        var (body, title) = forQuestions ? ("Ai_ConsentQuestionBody", "Ai_ConsentQuestionTitle") : ("Ai_ConsentBody", "Ai_ConsentTitle");
        if (!NativeDialogs.Confirm(owner, Loc.Format(body, Endpoint.Host), Loc.Get(title))) return false;
        _host.Settings.AiConsent = true;
        _host.SaveSettings();
        return true;
    }

    // ---------- screenshot translation engines ----------

    private HttpClient? _translateHttp;

    private HttpClient TranslateHttp => _translateHttp ??= MachineTranslationEngine.CreateHttpClient();

    /// <summary>The selected translation engine can be used: the AI service is set up, or the translation service has its keys.</summary>
    public bool IsTranslationConfigured => IsTranslationEngineConfigured(_host.Settings.TranslateEngine);

    public bool IsTranslationEngineConfigured(string id) =>
        id == TranslationEngines.Ai ? IsConfigured : TranslationEngines.HasCredentials(_host.Settings, id);

    /// <summary>The engine <paramref name="id"/> (default: the selected one) with the saved credentials.</summary>
    public ITranslationEngine CreateTranslationEngine(string? id = null)
    {
        var s = _host.Settings;
        return (id ?? s.TranslateEngine) switch
        {
            TranslationEngines.Azure => new AzureTranslationEngine(TranslateHttp, SecretStore.Unprotect(s.AzureTranslatorKey), s.AzureTranslatorRegion),
            TranslationEngines.DeepL => new DeepLTranslationEngine(TranslateHttp, SecretStore.Unprotect(s.DeepLKey)),
            TranslationEngines.Google => new GoogleTranslationEngine(TranslateHttp, SecretStore.Unprotect(s.GoogleTranslateKey)),
            TranslationEngines.Baidu => new BaiduTranslationEngine(TranslateHttp, s.BaiduAppId, SecretStore.Unprotect(s.BaiduSecret)),
            TranslationEngines.Tencent => new TencentTranslationEngine(TranslateHttp, SecretStore.Unprotect(s.TencentSecretId),
                SecretStore.Unprotect(s.TencentSecretKey), s.TencentRegion),
            _ => new LlmTranslationEngine(Client, Endpoint),
        };
    }

    /// <summary>
    /// Asks once per translation service whether recognized text may be sent to it (the AI engine uses the AI consent).
    /// New credentials for the same service don't ask again; another service does.
    /// </summary>
    public bool EnsureTranslateConsent(nint owner, ITranslationEngine engine)
    {
        if (engine.IsGenerativeAi) return EnsureConsent(owner);
        if (_host.Settings.TranslateConsentEngine == engine.Id) return true;
        var body = Loc.Format("Translate_ConsentBody", Loc.Get("Translate_Engine_" + engine.Id), engine.Host);
        if (!NativeDialogs.Confirm(owner, body, Loc.Get("Translate_ConsentTitle"))) return false;
        _host.Settings.TranslateConsentEngine = engine.Id;
        _host.SaveSettings();
        return true;
    }

    /// <summary>A translation failure in words the user can act on (machine translation errors point to its settings).</summary>
    public static string DescribeTranslation(Exception e, ITranslationEngine engine) => engine.IsGenerativeAi ? Describe(e) : e switch
    {
        AiException { Kind: AiErrorKind.Unauthorized } a => Loc.Format("Translate_ErrorKey", a.Message),
        AiException { Kind: AiErrorKind.BadReply } => Loc.Get("Translate_ErrorReply"),
        _ => Describe(e),
    };

    // ---------- end of screenshot translation engines ----------

    /// <summary>Opens a chat about the image.</summary>
    public void Ask(PinImage image, IReadOnlyList<OcrLine>? knownLines = null)
    {
        if (!IsConfigured || !EnsureConsent(0)) return;
        new Views.AiChatWindow(_host, this, image, knownLines).Activate();
    }

    /// <summary>OCR text of an image (for models that can't see images).</summary>
    public Task<IReadOnlyList<OcrLine>> RecognizeAsync(PinImage image) => _host.Pins.RecognizeAsync(image.Bgra, image.Width, image.Height);

    /// <summary>
    /// Translates the text in <paramref name="image"/> and shows the result on a pin (an existing one, or a new pin at
    /// <paramref name="position"/>). The pin's menu switches between original and translation.
    /// </summary>
    public async Task TranslateAsync(PinImage image, PointI position, PinWindow? existing)
    {
        if (!IsTranslationConfigured) return;
        var engine = CreateTranslationEngine();
        if (!EnsureTranslateConsent(existing?.Handle ?? 0, engine)) return;
        var pin = existing ?? _host.Pins.Pin(image, position);
        pin.Status = Loc.Get("Ai_Translating");
        try
        {
            var lines = await RecognizeAsync(image);
            if (lines.Count == 0)
            {
                await ShowStatusAsync(pin, Loc.Get("Ai_NoText"));
                return;
            }
            var blocks = Translation.Group(lines);
            var target = Translation.TargetLanguage(_host.Settings.AiTranslateTo, string.Join(' ', blocks.Select(b => b.Text)));
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(90));
            var texts = await engine.TranslateAsync(blocks.Select(b => b.Text).ToList(), target, cts.Token);
            var translated = await Task.Run(() => TranslationRenderer.Render(image, blocks, texts));
            if (pin.IsClosed) return;
            pin.ShowAlternate(translated, aiGenerated: engine.IsGenerativeAi);
            pin.Status = null;
        }
        catch (Exception e)
        {
            Log.Warn($"Translate ({engine.Id}): {e.GetType().Name}: {(e is AiException a ? a.Kind.ToString() : "")} {e.Message}");
            await ShowStatusAsync(pin, DescribeTranslation(e, engine));
        }
    }

    private static async Task ShowStatusAsync(PinWindow pin, string text)
    {
        pin.Status = text;
        await Task.Delay(TimeSpan.FromSeconds(6));
        if (!pin.IsClosed && pin.Status == text) pin.Status = null;
    }

    /// <summary>A failure in words the user can act on.</summary>
    public static string Describe(Exception e) => e switch
    {
        AiException { Kind: AiErrorKind.Unauthorized } => Loc.Get("Ai_ErrorKey"),
        AiException { Kind: AiErrorKind.NotFound } => Loc.Get("Ai_ErrorNotFound"),
        AiException { Kind: AiErrorKind.RateLimited } => Loc.Get("Ai_ErrorRate"),
        AiException { Kind: AiErrorKind.ImageNotSupported } => Loc.Get("Ai_ErrorVision"),
        AiException { Kind: AiErrorKind.Network } a => Loc.Format("Ai_ErrorNetwork", a.Message),
        AiException { Kind: AiErrorKind.Timeout } or OperationCanceledException => Loc.Get("Ai_ErrorTimeout"),
        AiException { Kind: AiErrorKind.BadReply } => Loc.Get("Ai_ErrorReply"),
        AiException { Kind: AiErrorKind.QuotaExceeded } a => Loc.Format("Translate_ErrorQuota", a.Message),
        AiException { Kind: AiErrorKind.ServiceNotEnabled } a => Loc.Format("Translate_ErrorNotEnabled", a.Message),
        _ => Loc.Format("Ai_ErrorOther", e.Message),
    };

    public void Dispose()
    {
        Client.Dispose();
        _translateHttp?.Dispose();
    }
}
