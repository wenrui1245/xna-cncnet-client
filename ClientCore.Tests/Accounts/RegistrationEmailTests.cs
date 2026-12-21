using ClientCore.Accounts;
using Xunit;

namespace ClientCore.Tests.Accounts;

public class RegistrationEmailTests
{
    [Theory]
    [InlineData("someone@GAMAIL.COM", "gmail.com")]
    [InlineData("name@qq.con", "qq.com")]
    [InlineData("person@outlok.com", "outlook.com")]
    public void SuggestsButDoesNotRewrite(string value, string domain)
    {
        Assert.False(RegistrationEmail.TryParse(value, out var address, out var suggestion));
        Assert.Null(address);
        Assert.Equal(domain, suggestion);
    }

    [Theory]
    [InlineData(" first.last+tag@Mail.Example.ORG ", "first.last+tag@mail.example.org")]
    [InlineData("user@例子.公司", "user@xn--fsqu00a.xn--55qx5d")]
    [InlineData("name@sub-domain.school.edu.cn", "name@sub-domain.school.edu.cn")]
    public void AllowsCustomAndInternationalDomains(string value, string normalized)
    {
        Assert.True(RegistrationEmail.TryParse(value, out var address, out var suggestion));
        Assert.Equal(normalized, address);
        Assert.Null(suggestion);
    }

    [Theory]
    [InlineData("a@@gmail.com")]
    [InlineData("user@-gmail.com")]
    [InlineData("user@gmail..com")]
    [InlineData("user@gmail.com.")]
    [InlineData("user@123.45.67.89")]
    [InlineData("a..b@gmail.com")]
    [InlineData("a b@gmail.com")]
    [InlineData("a@gmail")]
    [InlineData("a@b_c.com")]
    [InlineData("user@gmail.com\r\nBcc: other")]
    public void RejectsMalformedAddresses(string value)
    {
        Assert.False(RegistrationEmail.TryParse(value, out _, out _));
    }
}
