using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.IdentityModel.Tokens;

namespace Fakturio.Api.Services.Integrations;

/// <summary>Builds MF SR eInvoice <c>X-API-Key</c> JWT (RS256, ~10 min exp, unique jti).</summary>
public static class MfEinvoiceAuth
{
    public static string CreateApiKeyJwt(int userId, string privateKeyPem)
    {
        using var rsa = RSA.Create();
        rsa.ImportFromPem(privateKeyPem);

        // Clone key material so SigningCredentials outlives the using scope of Import.
        var key = new RsaSecurityKey(RSA.Create(rsa.ExportParameters(true)))
        {
            KeyId = Guid.NewGuid().ToString("N")
        };

        var credentials = new SigningCredentials(key, SecurityAlgorithms.RsaSha256)
        {
            CryptoProviderFactory = new CryptoProviderFactory { CacheSignatureProviders = false }
        };

        var now = DateTime.UtcNow;
        var jti = Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N")[..8];
        var token = new JwtSecurityToken(
            claims:
            [
                new Claim("sub", userId.ToString(), ClaimValueTypes.Integer32),
                new Claim(JwtRegisteredClaimNames.Jti, jti),
            ],
            notBefore: now.AddSeconds(-30),
            expires: now.AddMinutes(9),
            signingCredentials: credentials);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}
