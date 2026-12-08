using System.Runtime.InteropServices.WindowsRuntime;
using System.Text;
using ClipNest.App.Ai;
using ClipNest.Core.Ai;
using ClipNest.Core.Capture;
using ClipNest.Platform;
using ClipNest.Platform.Capture;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Graphics;
using Windows.System;

namespace ClipNest.App.Views;

/// <summary>
/// "Ask AI" about a screenshot: the image on the left, a streamed conversation on the right. The first question
/// carries the image (vision models) or its OCR text (text-only models).
/// </summary>
public sealed partial class AiChatWindow : Window
{
    private const int MaxImageSide = 2048;
    private const string SystemPrompt =
        "You are a helpful assistant inside a screenshot tool. The user shares a screenshot and asks about it. " +
        "Answer in the language of the question, clearly and concisely. Use Markdown; put code in fenced code blocks.";

    private readonly AppHost _host;
    private readonly AiService _ai;
    private readonly PinImage _image;
    private readonly IReadOnlyList<OcrLine>? _knownLines;
    private readonly List<ChatMessage> _history = [];
    private readonly StackPanel _messages;
    private readonly ScrollViewer _scroller;
    private readonly TextBox _input;
    private readonly Button _send;
    private CancellationTokenSource? _cts;
    private string _model = "";
    private byte[]? _png;

    internal AiChatWindow(AppHost host, AiService ai, PinImage image, IReadOnlyList<OcrLine>? knownLines)
    {
        _host = host;
        _ai = ai;
        _image = image;
        _knownLines = knownLines;
        Title = Loc.Get("Ai_ChatTitle");
        ExtendsContentIntoTitleBar = true;
        SystemBackdrop = new MicaBackdrop();
        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "ClipNest.ico"));

        var picture = new Image { Source = ToBitmap(image), Stretch = Stretch.Uniform, VerticalAlignment = VerticalAlignment.Top };
        var imagePane = new Border
        {
            Margin = new Thickness(16, 44, 8, 16),
            CornerRadius = new CornerRadius(8),
            Background = ThemeManager.Brush("CardBackgroundFillColorDefaultBrush"),
            Padding = new Thickness(8),
            Child = picture, // scaled to fit the pane
        };

        _messages = new StackPanel
        {
            Spacing = 12,
            Padding = new Thickness(0, 0, 12, 0),
            // New messages slide in.
            ChildrenTransitions = new Microsoft.UI.Xaml.Media.Animation.TransitionCollection { new Microsoft.UI.Xaml.Media.Animation.EntranceThemeTransition { IsStaggeringEnabled = false } },
        };
        _scroller = new ScrollViewer { Content = _messages, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };

        var prompts = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        foreach (var key in new[] { "Ai_PromptExplain", "Ai_PromptExtract", "Ai_PromptSummarize", "Ai_PromptError" })
        {
            var b = new Button { Content = Loc.Get(key), FontSize = 12, Padding = new Thickness(10, 4, 10, 4) };
            b.Click += (_, _) => _ = SendAsync(Loc.Get(key));
            prompts.Children.Add(b);
        }
        var promptScroller = new ScrollViewer
        {
            Content = prompts,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            HorizontalScrollMode = ScrollMode.Enabled,
        };

        _input = new TextBox
        {
            PlaceholderText = Loc.Get("Ai_InputPlaceholder"),
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            MaxHeight = 140,
        };
        _input.PreviewKeyDown += Input_PreviewKeyDown;
        _send = new Button { Content = Loc.Get("Ai_Send"), Style = (Style)Application.Current.Resources["AccentButtonStyle"], MinWidth = 80, VerticalAlignment = VerticalAlignment.Bottom };
        _send.Click += (_, _) =>
        {
            if (_cts is not null) _cts.Cancel();
            else _ = SendAsync(_input.Text);
        };
        var inputRow = new Grid { ColumnSpacing = 8, ColumnDefinitions = { new ColumnDefinition(), new ColumnDefinition { Width = GridLength.Auto } } };
        inputRow.Children.Add(_input);
        Grid.SetColumn(_send, 1);
        inputRow.Children.Add(_send);

        // Model switcher: the models fetched in settings, plus the current one.
        _model = _ai.Endpoint.Model;
        var models = new ComboBox { MinWidth = 220, FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
        foreach (var m in _ai.Models.Prepend(_model).Distinct(StringComparer.OrdinalIgnoreCase)) models.Items.Add(m);
        models.SelectedItem = _model;
        models.SelectionChanged += (_, _) =>
        {
            if (models.SelectedItem is not string chosen || chosen == _model) return;
            _model = chosen;
            _ai.RememberModel(chosen);
        };
        var hostText = new TextBlock
        {
            Text = _ai.Endpoint.Host + (_ai.Vision ? "" : " · " + Loc.Get("Ai_TextOnly")),
            FontSize = 11,
            VerticalAlignment = VerticalAlignment.Center,
            Foreground = ThemeManager.Brush("TextFillColorTertiaryBrush"),
        };
        var model = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Children = { models, hostText } };

        var chat = new Grid
        {
            Margin = new Thickness(8, 44, 16, 16),
            RowSpacing = 10,
            RowDefinitions =
            {
                new RowDefinition(), new RowDefinition { Height = GridLength.Auto },
                new RowDefinition { Height = GridLength.Auto }, new RowDefinition { Height = GridLength.Auto },
            },
        };
        chat.Children.Add(_scroller);
        Grid.SetRow(promptScroller, 1);
        Grid.SetRow(inputRow, 2);
        Grid.SetRow(model, 3);
        chat.Children.Add(promptScroller);
        chat.Children.Add(inputRow);
        chat.Children.Add(model);

        var title = new TextBlock { Text = Loc.Get("Ai_ChatTitle"), Margin = new Thickness(16, 10, 0, 0), FontSize = 12, VerticalAlignment = VerticalAlignment.Top };
        var root = new Grid { ColumnDefinitions = { new ColumnDefinition { Width = new GridLength(2, GridUnitType.Star) }, new ColumnDefinition { Width = new GridLength(3, GridUnitType.Star) } } };
        root.Children.Add(imagePane);
        Grid.SetColumn(chat, 1);
        root.Children.Add(chat);
        root.Children.Add(title);
        Content = root;
        SetTitleBar(title);
        ThemeManager.Register(this);

        var (work, scale) = DisplayHelper.GetCursorMonitor();
        var w = (int)(960 * scale);
        var h = (int)(640 * scale);
        AppWindow.MoveAndResize(new RectInt32(work.X + (work.Width - w) / 2, work.Y + (work.Height - h) / 3, w, h));
        Activated += (_, _) => _input.Focus(FocusState.Programmatic);
        Closed += (_, _) => _cts?.Cancel();
    }

    private static WriteableBitmap ToBitmap(PinImage image)
    {
        var bitmap = new WriteableBitmap(image.Width, image.Height);
        using (var stream = bitmap.PixelBuffer.AsStream()) stream.Write(image.Bgra, 0, image.Bgra.Length);
        bitmap.Invalidate();
        return bitmap;
    }

    private void Input_PreviewKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key != VirtualKey.Enter) return;
        var shift = Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Shift)
            .HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);
        if (shift) return; // new line
        e.Handled = true;
        _ = SendAsync(_input.Text);
    }

    /// <summary>The first question carries the screenshot: the image itself, or the text in it for text-only models.</summary>
    private async Task<ChatMessage> FirstMessageAsync(string question)
    {
        if (_ai.Vision)
        {
            _png ??= await Task.Run(() =>
            {
                var img = _image;
                var longest = Math.Max(img.Width, img.Height);
                if (longest <= MaxImageSide) return _host.Images.EncodePng(img.Bgra, img.Width, img.Height);
                var scale = (double)MaxImageSide / longest;
                int w = Math.Max(1, (int)(img.Width * scale)), h = Math.Max(1, (int)(img.Height * scale));
                return _host.Images.EncodePng(ImageOps.Resize(img.Bgra, img.Width, img.Height, w, h), w, h);
            });
            return ChatMessage.User(question, _png);
        }
        var lines = _knownLines is { Count: > 0 } known ? known : await _ai.RecognizeAsync(_image);
        var text = OcrText.Join(lines);
        return ChatMessage.User($"Text recognized in the screenshot:\n\"\"\"\n{text}\n\"\"\"\n\n{question}");
    }

    private async Task SendAsync(string question)
    {
        question = question.Trim();
        if (question.Length == 0 || _cts is not null) return;
        _input.Text = "";
        AddBubble(user: true).Child = new TextBlock
        {
            Text = question,
            TextWrapping = TextWrapping.Wrap,
            IsTextSelectionEnabled = true,
            Foreground = ThemeManager.Brush("TextOnAccentFillColorPrimaryBrush"),
        };
        var answer = AddBubble(user: false);
        answer.Child = new TextBlock { Text = "…", Foreground = ThemeManager.Brush("TextFillColorSecondaryBrush") };
        _cts = new CancellationTokenSource(TimeSpan.FromMinutes(3));
        _send.Content = Loc.Get("Ai_Stop");
        var sb = new StringBuilder();
        var added = 0;
        var lastRender = 0L;
        try
        {
            var message = _history.Count == 0 ? await FirstMessageAsync(question) : ChatMessage.User(question);
            _history.Add(message);
            added = 1;
            List<ChatMessage> conversation = [ChatMessage.System(SystemPrompt), .. _history];
            var endpoint = _ai.Endpoint with { Model = _model };
            await foreach (var delta in _ai.Client.StreamAsync(endpoint, conversation, _cts.Token))
            {
                sb.Append(delta);
                // Re-render the Markdown a few times a second while it streams.
                var now = Environment.TickCount64;
                if (now - lastRender >= 120)
                {
                    lastRender = now;
                    answer.Child = RenderMarkdown(sb.ToString(), final: false);
                    _scroller.ChangeView(null, _scroller.ScrollableHeight, null, disableAnimation: true);
                }
            }
            _history.Add(ChatMessage.Assistant(sb.ToString()));
            answer.Child = RenderMarkdown(sb.ToString(), final: true);
        }
        catch (Exception e)
        {
            if (added == 1) _history.RemoveAt(_history.Count - 1); // so asking again starts from the same place
            var stopped = e is OperationCanceledException && _cts?.IsCancellationRequested == true && sb.Length > 0;
            if (!stopped) Log.Warn($"Ask AI: {e.GetType().Name}: {e.Message}");
            ShowError(answer, sb.ToString(), stopped ? Loc.Get("Ai_Stopped") : AiService.Describe(e), question);
        }
        finally
        {
            _cts?.Dispose();
            _cts = null;
            _send.Content = Loc.Get("Ai_Send");
            _scroller.ChangeView(null, _scroller.ScrollableHeight, null);
        }
    }

    /// <summary>Adds an empty message bubble (its content is set by the caller).</summary>
    private Border AddBubble(bool user)
    {
        var bubble = new Border
        {
            Padding = new Thickness(14, 10, 14, 10),
            CornerRadius = new CornerRadius(8),
            HorizontalAlignment = user ? HorizontalAlignment.Right : HorizontalAlignment.Stretch,
            MaxWidth = user ? 480 : double.PositiveInfinity,
            Background = ThemeManager.Brush(user ? "AccentFillColorDefaultBrush" : "CardBackgroundFillColorDefaultBrush"),
        };
        _messages.Children.Add(bubble);
        return bubble;
    }

    /// <summary>
    /// The answer as formatted text: headings, paragraphs, lists, quotes, inline bold / italic / code / links, and code
    /// blocks with a copy button. <paramref name="final"/> adds "Copy answer".
    /// </summary>
    private UIElement RenderMarkdown(string text, bool final)
    {
        var panel = new StackPanel { Spacing = 6 };
        RichTextBlock? rich = null;
        RichTextBlock Rich()
        {
            if (rich is not null) return rich;
            rich = new RichTextBlock { IsTextSelectionEnabled = true, TextWrapping = TextWrapping.Wrap, LineHeight = 22 };
            panel.Children.Add(rich);
            return rich;
        }

        foreach (var block in Markdown.Parse(text))
        {
            switch (block.Kind)
            {
                case MdBlockKind.Code:
                    rich = null;
                    panel.Children.Add(CodeBlock(block.Code));
                    continue;
                case MdBlockKind.Rule:
                    rich = null;
                    panel.Children.Add(new Border { Height = 1, Margin = new Thickness(0, 4, 0, 4), Background = ThemeManager.Brush("DividerStrokeColorDefaultBrush") });
                    continue;
            }
            var p = new Paragraph { Margin = new Thickness(0, 0, 0, 6) };
            switch (block.Kind)
            {
                case MdBlockKind.Heading:
                    p.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
                    p.FontSize = block.Level switch { 1 => 20, 2 => 18, 3 => 16, _ => 15 };
                    p.Margin = new Thickness(0, 6, 0, 4);
                    break;
                case MdBlockKind.Bullet:
                    p.Margin = new Thickness(16 + block.Level * 18, 0, 0, 2);
                    p.TextIndent = -14;
                    p.Inlines.Add(new Run { Text = block.Level == 0 ? "•  " : "◦  " });
                    break;
                case MdBlockKind.Numbered:
                    p.Margin = new Thickness(16 + block.Level * 18, 0, 0, 2);
                    p.TextIndent = -16;
                    p.Inlines.Add(new Run { Text = block.Number.ToString(System.Globalization.CultureInfo.InvariantCulture) + ".  " });
                    break;
                case MdBlockKind.Quote:
                    p.Margin = new Thickness(12, 0, 0, 6);
                    p.Foreground = ThemeManager.Brush("TextFillColorSecondaryBrush");
                    p.Inlines.Add(new Run { Text = "▍ ", Foreground = ThemeManager.Brush("AccentTextFillColorPrimaryBrush") });
                    break;
            }
            foreach (var inline in block.Inlines) AddInline(p, inline);
            Rich().Blocks.Add(p);
        }

        if (final)
        {
            var copyAll = new HyperlinkButton { Content = Loc.Get("Ai_CopyAnswer"), Padding = new Thickness(0), FontSize = 12 };
            copyAll.Click += (_, _) => _host.Writer.Write(new ClipboardPayload { Text = text }, plainText: true);
            var report = new HyperlinkButton { Content = Loc.Get("Ai_ReportContent"), Padding = new Thickness(0), FontSize = 12 };
            ToolTipService.SetToolTip(report, Loc.Get("Ai_ReportContentTip"));
            report.Click += (_, _) => _host.ReportAiContent("AI chat");
            panel.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 16, Children = { copyAll, report } });
        }
        return panel;
    }

    private static void AddInline(Paragraph p, MdInline inline)
    {
        // Line breaks inside a paragraph are kept.
        var parts = inline.Text.Split('\n');
        Span target = new Span();
        if (inline.Style.HasFlag(InlineStyle.Link) && inline.Url is { } url
            && Uri.TryCreate(url, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
        {
            target = new Hyperlink { NavigateUri = uri };
        }
        for (var i = 0; i < parts.Length; i++)
        {
            if (i > 0) target.Inlines.Add(new LineBreak());
            if (parts[i].Length == 0) continue;
            var run = new Run { Text = parts[i] };
            if (inline.Style.HasFlag(InlineStyle.Bold)) run.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
            if (inline.Style.HasFlag(InlineStyle.Italic)) run.FontStyle = Windows.UI.Text.FontStyle.Italic;
            if (inline.Style.HasFlag(InlineStyle.Strike)) run.TextDecorations = Windows.UI.Text.TextDecorations.Strikethrough;
            if (inline.Style.HasFlag(InlineStyle.Code))
            {
                run.FontFamily = new FontFamily("Cascadia Mono, Consolas");
                run.Foreground = ThemeManager.Brush("AccentTextFillColorPrimaryBrush");
            }
            target.Inlines.Add(run);
        }
        p.Inlines.Add(target);
    }

    private Border CodeBlock(string code)
    {
        var copy = new Button { Content = new FontIcon { Glyph = "", FontSize = 12 }, Padding = new Thickness(6), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top };
        ToolTipService.SetToolTip(copy, Loc.Get("Ai_CopyCode"));
        copy.Click += (_, _) => _host.Writer.Write(new ClipboardPayload { Text = code }, plainText: true);
        var grid = new Grid();
        grid.Children.Add(new TextBlock
        {
            Text = code,
            FontFamily = new FontFamily("Cascadia Mono, Consolas"),
            FontSize = 12.5,
            IsTextSelectionEnabled = true,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 36, 0),
        });
        grid.Children.Add(copy);
        return new Border
        {
            Background = ThemeManager.Brush("SubtleFillColorSecondaryBrush"),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(10, 8, 6, 8),
            Child = grid,
        };
    }

    private void ShowError(Border bubble, string partial, string message, string question)
    {
        var panel = new StackPanel { Spacing = 6 };
        if (partial.Length > 0) panel.Children.Add(RenderMarkdown(partial, final: false));
        panel.Children.Add(new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, Foreground = ThemeManager.Brush("SystemFillColorCriticalBrush") });
        var retry = new HyperlinkButton { Content = Loc.Get("Ai_Retry"), Padding = new Thickness(0) };
        retry.Click += (_, _) =>
        {
            _messages.Children.Remove(bubble);
            if (_messages.Children.Count > 0) _messages.Children.RemoveAt(_messages.Children.Count - 1); // the question
            _ = SendAsync(question);
        };
        panel.Children.Add(retry);
        bubble.Child = panel;
    }
}
