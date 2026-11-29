namespace Fakturio.Api.Dtos;

public record DeleteAccountRequest(string Password, string Confirmation);

public record LeaveCompanyRequest(string Password);

public record EraseCompanyRequest(string Password, string Confirmation);
