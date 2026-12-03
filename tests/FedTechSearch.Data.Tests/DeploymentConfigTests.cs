using System.Net;
using Microsoft.Extensions.Configuration;
using Npgsql;

namespace FedTechSearch.Data.Tests;

/// <summary>Settings used on AWS. No database needed.</summary>
public sealed class DeploymentConfigTests
{
    [Theory]
    [InlineData("198.51.100.10:46532", "198.51.100.10")]
    [InlineData("[2001:db8::1]:443", "2001:db8::1")]
    [InlineData("2001:db8::1:443", "2001:db8::1")]
    [InlineData(" 203.0.113.5:1 ", "203.0.113.5")]
    [InlineData("203.0.113.5", "203.0.113.5")]
    public void Viewer_address_header_is_parsed(string header, string expected) =>
        Assert.Equal(IPAddress.Parse(expected), ViewerAddress.Parse(header));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not-an-ip:80")]
    [InlineData("[2001:db8::1")]
    public void Bad_viewer_address_is_ignored(string? header) => Assert.Null(ViewerAddress.Parse(header));

    [Fact]
    public void Database_password_is_merged_into_the_connection_string()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Jobs"] = "Host=db.internal;Database=fedtech;Username=fedtech",
            ["Database:Password"] = "p@ss;word="
        }).Build();

        var merged = new NpgsqlConnectionStringBuilder(ServiceCollectionExtensions.ConnectionString(config));
        Assert.Equal("db.internal", merged.Host);
        Assert.Equal("p@ss;word=", merged.Password);
    }

    [Fact]
    public void Connection_string_is_unchanged_without_a_separate_password()
    {
        const string local = "Host=localhost;Database=fedtech;Username=fedtech;Password=fedtech";
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:Jobs"] = local }).Build();
        Assert.Equal(local, ServiceCollectionExtensions.ConnectionString(config));
    }
}
