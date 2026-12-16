namespace KanbanStudio.Api.Localization;

/// <summary>The interface languages the app supports (docs/adr/0002).</summary>
public static class Locales
{
    public const string ZhTw = "zh-TW";
    public const string En = "en";

    public static readonly IReadOnlyList<string> Supported = [ZhTw, En];

    public static bool IsSupported(string? locale) => locale is ZhTw or En;

    /// <summary>The supported locale named, or English when it is missing or unknown.</summary>
    public static string Normalize(string? locale) => IsSupported(locale) ? locale! : En;
}
