namespace EasyTutoring.Core.Tenancy;

public enum Role { Owner = 1, Teacher = 2, Parent = 3 }

/// <summary>Per-request tenant/user scope. Populated by the tenant endpoint filter (API) or the seeder.</summary>
public sealed class TenantContext
{
    public Guid? TenantId { get; set; }
    public Guid? UserId { get; set; }
    public Role? Role { get; set; }
    public string TimeZoneId { get; set; } = "Australia/Sydney";

    public bool IsOwner => Role == Tenancy.Role.Owner;
}
