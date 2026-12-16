using KanbanStudio.Api.Auth;

namespace KanbanStudio.Api.Tenancy;

/// <summary>The tenant the current request acts for, or null when there is none (sign-in, startup, design time).</summary>
public interface ITenantContext
{
    long? TenantId { get; }

    /// <summary>Whether the request comes from a Guest, whose Tenant gets a smaller AI quota (docs/adr/0005).</summary>
    bool IsGuest => false;
}

/// <summary>Reads the tenant from the <c>tenant_id</c> claim of the request's validated JWT.</summary>
public class HttpTenantContext : ITenantContext
{
    private readonly IHttpContextAccessor _accessor;

    public HttpTenantContext(IHttpContextAccessor accessor)
    {
        _accessor = accessor;
    }

    public long? TenantId => _accessor.HttpContext?.User.GetTenantId();

    public bool IsGuest => _accessor.HttpContext?.User.IsGuest() ?? false;
}
