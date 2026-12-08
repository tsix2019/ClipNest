using ClipNest.Core.Ai;
using ClipNest.Core.Capture;
using ClipNest.Platform;
using ClipNest.Platform.Ai;
using ClipNest.Platform.Capture;

namespace ClipNest.App.Ai;

/// <summary>
/// AI features over the user's own OpenAI-compatible endpoint: asking about a screenshot (chat window) and
/// translating it in place (pin). Nothing is sent before the user has agreed once.
/// </summary>
internal sealed class AiService : IDisposable
{
    private const int AskId = 1001;
    private const int TranslateId = 1002;
    private const int ReportId = 1003;

    private readonly AppHost _host;
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<PinWindow, object> _aiTranslated = []; // pins showing AI output (policy 11.16)

    public AiService(AppHost host)
    {
        _host = host;
        host.Pins.MenuExtensions.Add((AskId, "Pin_AskAi", pin => Ask(pin.Current, pin.Lines), () => IsConfigured));
        host.Pins.MenuExtensions.Add((TranslateId, "Pin_Translate", pin => _ = TranslateAsync(pin.Current, default, pin), () => IsConfigured));
        host.Pins.PinMenuExtensions.Add((ReportId, "Ai_ReportContent", _ => host.ReportAiContent("AI translation"), pin => _aiTranslated.TryGetValue(pin, out _)));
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
        if (!IsConfigured || !EnsureConsent(existing?.Handle ?? 0)) return;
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
            var reply = await Client.CompleteAsync(Endpoint, Translation.Prompt(blocks.Select(b => b.Text).ToList(), target), cts.Token);
            var texts = Translation.ParseReply(reply, blocks.Count) ?? throw new AiException(AiErrorKind.BadReply, reply);
            var translated = await Task.Run(() => TranslationRenderer.Render(image, blocks, texts));
            if (pin.IsClosed) return;
            pin.ShowAlternate(translated);
            _aiTranslated.AddOrUpdate(pin, true);
            pin.Status = null;
        }
        catch (Exception e)
        {
            Log.Warn($"Translate: {e.GetType().Name}: {e.Message}");
            await ShowStatusAsync(pin, Describe(e));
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
        _ => Loc.Format("Ai_ErrorOther", e.Message),
    };

    public void Dispose() => Client.Dispose();
}
