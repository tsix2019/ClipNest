namespace ClipNest.Core;

/// <summary>
/// "Report content" for AI output (Microsoft Store policy 11.16): opens a new GitHub issue with the ai-content label.
/// Nothing from the conversation is attached; the user pastes what they want to report.
/// </summary>
public static class ContentReport
{
    public const string NewIssueUrl = "https://github.com/tsix2019/ClipNest/issues/new";

    /// <param name="where">Where the content was shown, e.g. "AI chat" or "AI translation" (goes into the title).</param>
    public static string IssueUrl(string where) =>
        $"{NewIssueUrl}?labels=ai-content&title={Uri.EscapeDataString($"[AI content] {where}: ")}";
}
