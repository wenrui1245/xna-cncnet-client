using System;

namespace ClientCore.Accounts;

/// <summary>Metadata saved inside the account token's DPAPI-protected payload.</summary>
public sealed class RememberedAccountSession
{
    public const long MaximumLifetimeSeconds = 14 * 24 * 60 * 60;
    public string Token { get; set; } = string.Empty;
    public string Nickname { get; set; } = string.Empty;
    public string MaskedEmail { get; set; } = string.Empty;
    public int AccountId { get; set; }
    public long VerifiedAt { get; set; }
    public long ExpiresAt { get; set; }
    public long LastSeenAt { get; set; }

    public bool IsUsable(long now) => !string.IsNullOrEmpty(Token) &&
        !string.IsNullOrWhiteSpace(Nickname) && AccountId > 0 && VerifiedAt > 0 &&
        ExpiresAt > VerifiedAt && ExpiresAt - VerifiedAt <= MaximumLifetimeSeconds &&
        LastSeenAt >= VerifiedAt && LastSeenAt < ExpiresAt && now >= LastSeenAt - 300 && now < ExpiresAt;

    public void Observe(long now) => LastSeenAt = Math.Max(LastSeenAt, now);
}
