using ClipNest.Core.Ai;
using ClipNest.Platform.Ai;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ClipNest.App.Views;

/// <summary>Settings → AI → Screenshot translation: the engine choice and each service's credentials.</summary>
public sealed partial class SettingsWindow
{
    /// <summary>Where each service's keys are created (verified 2026-12).</summary>
    private static readonly Dictionary<string, string> TranslateKeyUrls = new()
    {
        [TranslationEngines.Azure] = "https://learn.microsoft.com/azure/ai-services/translator/how-to/create-translator-resource",
        [TranslationEngines.DeepL] = "https://www.deepl.com/your-account/keys",
        [TranslationEngines.Google] = "https://cloud.google.com/translate/docs/setup",
        [TranslationEngines.Baidu] = "https://fanyi-api.baidu.com/manage/developer",
        [TranslationEngines.Tencent] = "https://console.cloud.tencent.com/cam/capi",
    };

    private string SelectedTranslateEngine =>
        TranslateEngineBox.SelectedIndex >= 0 ? TranslationEngines.All[TranslateEngineBox.SelectedIndex] : TranslationEngines.Ai;

    private void LoadTranslation(Core.Settings.AppSettings s)
    {
        TranslateEngineBox.Items.Clear();
        foreach (var id in TranslationEngines.All) TranslateEngineBox.Items.Add(Loc.Get("Translate_Engine_" + id));
        TranslateEngineBox.SelectedIndex = Math.Max(0, TranslationEngines.All.ToList().IndexOf(s.TranslateEngine));
        AzureKeyBox.Password = SecretStore.Unprotect(s.AzureTranslatorKey);
        AzureRegionBox.Text = s.AzureTranslatorRegion;
        DeepLKeyBox.Password = SecretStore.Unprotect(s.DeepLKey);
        GoogleKeyBox.Password = SecretStore.Unprotect(s.GoogleTranslateKey);
        BaiduAppIdBox.Text = s.BaiduAppId;
        BaiduSecretBox.Password = SecretStore.Unprotect(s.BaiduSecret);
        TencentSecretIdBox.Password = SecretStore.Unprotect(s.TencentSecretId);
        TencentSecretKeyBox.Password = SecretStore.Unprotect(s.TencentSecretKey);
        TencentRegionBox.Text = s.TencentRegion;
        ShowTranslateFields();
    }

    private void ShowTranslateFields()
    {
        var id = SelectedTranslateEngine;
        AzureFields.Visibility = id == TranslationEngines.Azure ? Visibility.Visible : Visibility.Collapsed;
        DeepLFields.Visibility = id == TranslationEngines.DeepL ? Visibility.Visible : Visibility.Collapsed;
        GoogleFields.Visibility = id == TranslationEngines.Google ? Visibility.Visible : Visibility.Collapsed;
        BaiduFields.Visibility = id == TranslationEngines.Baidu ? Visibility.Visible : Visibility.Collapsed;
        TencentFields.Visibility = id == TranslationEngines.Tencent ? Visibility.Visible : Visibility.Collapsed;
        TranslateKeyLink.Visibility = TranslateKeyUrls.ContainsKey(id) ? Visibility.Visible : Visibility.Collapsed;
        TranslateHint.Text = Loc.Get("Settings_TranslateHint_" + id);
        TranslateTestResult.Text = "";
    }

    private void TranslateEngineBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || TranslateEngineBox.SelectedIndex < 0) return;
        var id = SelectedTranslateEngine;
        if (_host.Settings.TranslateEngine != id)
        {
            _host.Settings.TranslateEngine = id;
            _host.Settings.TranslateConsentEngine = ""; // another service: ask before sending anything to it
            Save();
        }
        ShowTranslateFields();
    }

    private void TranslateField_LostFocus(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        SaveTranslation();
    }

    /// <summary>Saves every credential field (secrets encrypted with DPAPI). New keys for the same service keep its consent.</summary>
    private void SaveTranslation()
    {
        var s = _host.Settings;
        s.AzureTranslatorKey = SecretStore.Protect(AzureKeyBox.Password.Trim());
        s.AzureTranslatorRegion = AzureRegionBox.Text.Trim();
        s.DeepLKey = SecretStore.Protect(DeepLKeyBox.Password.Trim());
        s.GoogleTranslateKey = SecretStore.Protect(GoogleKeyBox.Password.Trim());
        s.BaiduAppId = BaiduAppIdBox.Text.Trim();
        s.BaiduSecret = SecretStore.Protect(BaiduSecretBox.Password.Trim());
        s.TencentSecretId = SecretStore.Protect(TencentSecretIdBox.Password.Trim());
        s.TencentSecretKey = SecretStore.Protect(TencentSecretKeyBox.Password.Trim());
        var region = TencentRegionBox.Text.Trim();
        s.TencentRegion = region.Length > 0 ? region : TranslationEngines.DefaultTencentRegion;
        Save();
    }

    private void TranslateKeyLink_Click(object sender, RoutedEventArgs e)
    {
        if (TranslateKeyUrls.TryGetValue(SelectedTranslateEngine, out var url)) OpenUrl(url);
    }

    /// <summary>Translates "Hello" with the selected engine (only the word "Hello" is sent, so no consent is asked).</summary>
    private async void TranslateTestButton_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedTranslateEngine == TranslationEngines.Ai) SaveAi();
        else SaveTranslation();
        var id = SelectedTranslateEngine;
        if (!_host.Ai.IsTranslationEngineConfigured(id))
        {
            TranslateTestResult.Text = Loc.Get(id == TranslationEngines.Ai ? "Settings_AiTestIncomplete" : "Settings_TranslateTestIncomplete");
            return;
        }
        var engine = _host.Ai.CreateTranslationEngine(id);
        TranslateTestButton.IsEnabled = false;
        TranslateTestProgress.IsActive = true;
        TranslateTestResult.Text = "";
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(40));
            var target = Translation.TargetLanguage(_host.Settings.AiTranslateTo, "Hello");
            var result = await engine.TranslateAsync(["Hello"], target, cts.Token);
            var text = result.Count > 0 ? result[0].Trim() : "";
            TranslateTestResult.Text = Loc.Format("Settings_TranslateTestOk", text.Length > 40 ? text[..40] + "…" : text);
        }
        catch (Exception ex)
        {
            TranslateTestResult.Text = Ai.AiService.DescribeTranslation(ex, engine);
        }
        finally
        {
            TranslateTestButton.IsEnabled = true;
            TranslateTestProgress.IsActive = false;
        }
    }
}
