using PayFlow.Domain.Services;
using Shouldly;

namespace PayFlow.Domain.Tests;

public class OrderCodeParserTests
{
    [Theory]
    [InlineData("CHUYEN KHOAN SAN CAU LONG PF1001", "PF1001")]
    [InlineData("thanh toan pf-202601 ngay 07/12", "PF202601")]
    [InlineData("PF9999", "PF9999")]
    [InlineData("IBFT MBV PF123456 200K", "PF123456")]
    public void Extract_ValidTransferContent_ReturnsNormalizedOrderCode(string content, string expected)
    {
        var result = OrderCodeParser.Extract(content);

        result.ShouldBe(expected);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("CHUYEN KHOAN DAT SAN KHONG CO MA")]
    [InlineData("PF12")] // too short (< 4 digits)
    public void Extract_MissingOrInvalidOrderCode_ReturnsNull(string? content)
    {
        var result = OrderCodeParser.Extract(content);

        result.ShouldBeNull();
    }
}
