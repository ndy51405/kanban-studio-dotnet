namespace KanbanStudio.Api.Data.Entities;

public class User : ITenantOwned
{
    public long Id { get; set; }
    public long TenantId { get; set; }
    public string Username { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>The chosen Theme id, or null when the user has not chosen one (docs/adr/0003).</summary>
    public string? Theme { get; set; }

    /// <summary>The chosen Locale (<c>zh-TW</c> or <c>en</c>), or null when the user has not chosen one.</summary>
    public string? Locale { get; set; }

    public Tenant Tenant { get; set; } = null!;
}
