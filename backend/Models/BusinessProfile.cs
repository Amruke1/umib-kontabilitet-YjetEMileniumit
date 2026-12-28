using System.Text.Json.Serialization;

namespace MiniERP.Models;

public sealed class BusinessProfile
{
    public int Id { get; set; } = 1;
    [JsonIgnore]
    public Guid WorkspaceId { get; init; }
    public string Name { get; set; } = string.Empty;
    public string? RegistrationNumber { get; set; }
    public string? VatNumber { get; set; }
    public string? Email { get; set; }
    public string? Phone { get; set; }
    public string? Address { get; set; }
}
