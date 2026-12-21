using System.Security.Cryptography;
using System.Text;
using Landas.Web.Data;
using Landas.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace Landas.Web.Services.Accounts;

public class RecoveryCodeService(ApplicationDbContext db, TimeProvider time) : IRecoveryCodeService
{
    private const int CodeCount = 8;
    private const int CodeLength = 20;

    /// <summary>No 0, 1, I, L, O or U, which are easy to misread on paper.</summary>
    private const string Alphabet = "23456789ABCDEFGHJKMNPQRSTVWXYZ";

    public async Task<IReadOnlyList<string>> ReplaceAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var codes = Enumerable.Range(0, CodeCount).Select(_ => RandomNumberGenerator.GetString(Alphabet, CodeLength)).ToList();
        db.RecoveryCodes.RemoveRange(await db.RecoveryCodes.Where(c => c.UserId == userId).ToListAsync(cancellationToken));
        db.RecoveryCodes.AddRange(codes.Select(code => new RecoveryCode
        {
            UserId = userId,
            CodeHash = Hash(code),
            CreatedAt = time.GetUtcNow()
        }));
        await db.SaveChangesAsync(cancellationToken);
        return [.. codes.Select(code => string.Join('-', code.Chunk(5).Select(part => new string(part))))];
    }

    public Task<int> CountLeftAsync(Guid userId, CancellationToken cancellationToken = default) =>
        db.RecoveryCodes.CountAsync(c => c.UserId == userId && c.UsedAt == null, cancellationToken);

    public Task<Guid?> FindOwnerAsync(string code, CancellationToken cancellationToken = default)
    {
        var hash = Hash(code);
        return db.RecoveryCodes.Where(c => c.CodeHash == hash && c.UsedAt == null)
            .Select(c => (Guid?)c.UserId)
            .SingleOrDefaultAsync(cancellationToken);
    }

    public async Task<bool> UseAsync(string code, CancellationToken cancellationToken = default)
    {
        var hash = Hash(code);
        var now = time.GetUtcNow();

        // One UPDATE that still checks "unused", so two requests cannot both win.
        var changed = await db.RecoveryCodes.Where(c => c.CodeHash == hash && c.UsedAt == null)
            .ExecuteUpdateAsync(set => set.SetProperty(c => c.UsedAt, now), cancellationToken);
        return changed == 1;
    }

    /// <summary>
    /// Ignores spaces, dashes and case. A plain SHA-256 is enough here because the codes are long and random, unlike
    /// passwords.
    /// </summary>
    private static string Hash(string code)
    {
        var letters = string.Concat(code.Where(char.IsAsciiLetterOrDigit)).ToUpperInvariant();
        return Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(letters)));
    }
}
