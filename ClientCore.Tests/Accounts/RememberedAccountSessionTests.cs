using ClientCore.Accounts;
using Xunit;

namespace ClientCore.Tests.Accounts;

public class RememberedAccountSessionTests
{
    private const long Start = 1800000000;
    private static RememberedAccountSession Session() => new()
    {
        Token = "token", Nickname = "Player", AccountId = 42,
        VerifiedAt = Start, LastSeenAt = Start,
        ExpiresAt = Start + RememberedAccountSession.MaximumLifetimeSeconds
    };

    [Fact]
    public void ExpiresAtTheFixedFourteenDayBoundary()
    {
        var session = Session();
        Assert.True(session.IsUsable(session.ExpiresAt - 1));
        Assert.False(session.IsUsable(session.ExpiresAt));
        Assert.False(session.IsUsable(session.ExpiresAt + 1));
    }

    [Fact]
    public void ReopeningDoesNotExtendTheDeadline()
    {
        var session = Session();
        long original = session.ExpiresAt;
        session.Observe(Start + 13 * 86400);
        Assert.True(session.IsUsable(Start + 13 * 86400));
        Assert.Equal(original, session.ExpiresAt);
        Assert.False(session.IsUsable(Start + 14 * 86400));
    }

    [Fact]
    public void RejectsClockRollbackAndIncompleteOrExcessiveCredentials()
    {
        var session = Session();
        session.Observe(Start + 86400);
        Assert.False(session.IsUsable(Start));
        session = Session();
        session.AccountId = 0;
        Assert.False(session.IsUsable(Start));
        session = Session();
        session.ExpiresAt++;
        Assert.False(session.IsUsable(Start));
    }
}
