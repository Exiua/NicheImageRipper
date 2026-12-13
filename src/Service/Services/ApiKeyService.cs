using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using NicheImageRipper.Service.Contexts;
using NicheImageRipper.Service.Models;

namespace NicheImageRipper.Service.Services;
public class ApiKeyService(ApplicationDbContext context) : IApiKeyService
{
    /// <summary>How stale <see cref="ApiKey.LastUsedUtc"/> may get, so not every request writes to the database.</summary>
    internal static readonly TimeSpan LastUsedUpdateInterval = TimeSpan.FromMinutes(1);

    public async Task<CreateApiKeyResult> CreateAsync(string name, string? ownerId, DateTime? expiresUtc, CancellationToken cancellationToken = default)
    {
        var(prefix, rawKey) = ApiKeyGenerator.Generate();
        var hash = ApiKeyHasher.Hash(rawKey);
        var entity = new ApiKey
        {
            Id = Guid.NewGuid(),
            Name = name,
            KeyPrefix = prefix,
            KeyHash = hash,
            OwnerId = ownerId,
            CreatedUtc = DateTime.UtcNow,
            ExpiresUtc = expiresUtc,
            IsRevoked = false
        };
        context.ApiKeys.Add(entity);
        await context.SaveChangesAsync(cancellationToken: cancellationToken);
        return new CreateApiKeyResult
        {
            Id = entity.Id,
            Name = entity.Name,
            Prefix = entity.KeyPrefix,
            RawKey = rawKey
        };
    }

    public async Task<ApiKeyValidationResult?> ValidateAsync(string rawApiKey, CancellationToken cancellationToken = default)
    {
        var dotIndex = rawApiKey.IndexOf('.');
        if (dotIndex <= 0)
        {
            return null;
        }

        var prefix = rawApiKey[..dotIndex];
        var hash = ApiKeyHasher.Hash(rawApiKey);
        var entity = await context.ApiKeys.FirstOrDefaultAsync(x => x.KeyPrefix == prefix, cancellationToken: cancellationToken);
        if (entity == null)
        {
            return null;
        }

        if (entity.IsRevoked)
        {
            return null;
        }

        if (entity.ExpiresUtc.HasValue && entity.ExpiresUtc.Value <= DateTime.UtcNow)
        {
            return null;
        }

        if (!string.Equals(entity.KeyHash, hash, StringComparison.Ordinal))
        {
            return null;
        }

        var now = DateTime.UtcNow;
        if (entity.LastUsedUtc is not { } lastUsed || now - lastUsed >= LastUsedUpdateInterval)
        {
            entity.LastUsedUtc = now;
            await context.SaveChangesAsync(cancellationToken: cancellationToken);
        }

        return new ApiKeyValidationResult
        {
            Id = entity.Id,
            Name = entity.Name,
            OwnerId = entity.OwnerId
        };
    }

    public async Task<bool> RevokeAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var entity = await context.ApiKeys.FirstOrDefaultAsync(x => x.Id == id, cancellationToken: cancellationToken);
        if (entity == null)
        {
            return false;
        }

        entity.IsRevoked = true;
        await context.SaveChangesAsync(cancellationToken: cancellationToken);
        return true;
    }
}

public static class ApiKeyGenerator
{
    /// <summary>Marks a string as one of our API keys.</summary>
    private const string KeyPrefixMarker = "ak_";

    /// <summary>Random bytes in the public prefix, which identifies a key without revealing its secret.</summary>
    private const int PrefixByteLength = 6;

    /// <summary>Random bytes in the secret part of a key.</summary>
    private const int SecretByteLength = 32;

    public static (string Prefix, string FullKey) Generate()
    {
        var prefixBytes = RandomNumberGenerator.GetBytes(PrefixByteLength);
        var secretBytes = RandomNumberGenerator.GetBytes(SecretByteLength);
        var prefix = KeyPrefixMarker + Convert.ToHexString(prefixBytes);
        var secret = Convert.ToBase64String(secretBytes).Replace("+", "").Replace("/", "").Replace("=", "");
        var fullKey = $"{prefix}.{secret}";
        return (prefix, fullKey);
    }
}

public static class ApiKeyHasher
{
    public static string Hash(string apiKey)
    {
        var bytes = Encoding.UTF8.GetBytes(apiKey);
        var hash = SHA256.HashData(bytes);
        return Convert.ToHexString(hash);
    }
}