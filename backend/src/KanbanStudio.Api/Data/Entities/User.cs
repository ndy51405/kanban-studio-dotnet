namespace KanbanStudio.Api.Data.Entities;

public class User : ITenantOwned
{
    public long Id { get; set; }
    public long TenantId { get; set; }
    public string Username { get; set; } = string.Empty;
    /// <summary>Empty for a Guest, who has no password until they upgrade (docs/adr/0005).</summary>
    public string PasswordHash { get; set; } = string.Empty;

    /// <summary>A Guest: started without a username or password. Never inferred from the name (docs/adr/0005).</summary>
    public bool IsGuest { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>The chosen Theme id, or null when the user has not chosen one (docs/adr/0003).</summary>
    public string? Theme { get; set; }

    /// <summary>The chosen Locale (<c>zh-TW</c> or <c>en</c>), or null when the user has not chosen one.</summary>
    public string? Locale { get; set; }

    public Tenant Tenant { get; set; } = null!;
}
