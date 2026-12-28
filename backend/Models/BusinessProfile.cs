namespace MiniERP.Models;

// One installation belongs to exactly one business. Client installations use separate databases.
public sealed class BusinessProfile
{
    public int Id { get; set; } = 1;
    public string Name { get; set; } = string.Empty;
    public string? RegistrationNumber { get; set; }
    public string? Email { get; set; }
    public string? Phone { get; set; }
    public string? Address { get; set; }
}
