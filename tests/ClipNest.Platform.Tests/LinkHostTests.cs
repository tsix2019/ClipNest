using System.Net;
using ClipNest.Platform;

namespace ClipNest.Platform.Tests;

public class LinkHostTests
{
    [Theory]
    [InlineData("example.com")]
    [InlineData("www.bilibili.com")]
    [InlineData("WWW.Example.COM.")]
    [InlineData("8.8.8.8")]
    [InlineData("1.1.1.1")]
    [InlineData("172.32.0.1")]
    [InlineData("100.128.0.1")]
    [InlineData("[2606:4700:4700::1111]")]
    [InlineData("2001:db8::1")]
    [InlineData("xn--fiqs8s.cn")]
    public void Public_hosts_are_allowed(string host) => Assert.True(LinkTitleFetcher.IsPublicHost(host));

    [Theory]
    [InlineData("localhost")]
    [InlineData("LOCALHOST.")]
    [InlineData("intranet")]
    [InlineData("nas")]
    [InlineData("printer.local")]
    [InlineData("app.localhost")]
    [InlineData("wiki.corp")]
    [InlineData("jira.internal")]
    [InlineData("router.lan")]
    [InlineData("nas.home.arpa")]
    [InlineData("127.0.0.1")]
    [InlineData("127.10.0.5")]
    [InlineData("10.1.2.3")]
    [InlineData("172.16.0.1")]
    [InlineData("172.31.255.255")]
    [InlineData("192.168.1.1")]
    [InlineData("169.254.10.10")]
    [InlineData("100.64.0.1")]
    [InlineData("0.0.0.0")]
    [InlineData("224.0.0.1")]
    [InlineData("255.255.255.255")]
    [InlineData("[::1]")]
    [InlineData("::")]
    [InlineData("fe80::1")]
    [InlineData("fd12:3456::1")]
    [InlineData("fc00::1")]
    [InlineData("ff02::1")]
    [InlineData("::ffff:192.168.0.1")]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData(null)]
    public void Local_and_private_hosts_are_skipped(string? host) => Assert.False(LinkTitleFetcher.IsPublicHost(host));

    [Fact]
    public void Mapped_public_address_is_public() =>
        Assert.True(LinkTitleFetcher.IsPublicAddress(IPAddress.Parse("::ffff:8.8.8.8")));

    [Fact]
    public async Task Private_links_are_not_fetched()
    {
        using var fetcher = new LinkTitleFetcher();
        // No server is listening there; the point is that nothing is attempted and the answer is immediate.
        Assert.Null(await fetcher.FetchAsync("http://127.0.0.1:9/", TestContext.Current.CancellationToken));
        Assert.Null(await fetcher.FetchAsync("http://intranet/approve?id=1", TestContext.Current.CancellationToken));
    }
}
