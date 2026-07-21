using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;

namespace HookOps.Infrastructure.Persistence;

public sealed class ApiKeyService(HookOpsDbContext db)
{
    public Task<bool> IsValidAsync(string rawKey, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(rawKey)) return Task.FromResult(false);
        var hash = Hash(rawKey);
        return db.ApiKeys.AsNoTracking().AnyAsync(x => x.KeyHash == hash && x.IsActive, ct);
    }
    public static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
}
