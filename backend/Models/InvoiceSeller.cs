using System.Text.Json;

namespace MiniERP.Models;

public sealed record InvoiceSeller(string Name, string? RegistrationNumber, string? Email, string? Phone,
    string? Address, bool Reconstructed = false)
{
    public static InvoiceSeller FromProfile(BusinessProfile profile, bool reconstructed = false) =>
        new(profile.Name, profile.RegistrationNumber, profile.Email, profile.Phone, profile.Address, reconstructed);

    public string Serialize() => JsonSerializer.Serialize(this, JsonSerializerOptions.Web);

    public static InvoiceSeller? Deserialize(string? snapshot) => snapshot is null ? null :
        JsonSerializer.Deserialize<InvoiceSeller>(snapshot, JsonSerializerOptions.Web);
}
