using MedicalCenter.Api.Security;

using Microsoft.Extensions.Configuration;

namespace MedicalCenter.UnitTests.Api;

/// <summary>The SPA's allowed origins: spelled as browsers send them, and nothing that isn't an origin.</summary>
public sealed class SpaCorsTests
{
    [Theory]
    [InlineData("http://localhost:4200", "http://localhost:4200")]
    [InlineData("https://Clinic.Example/", "https://clinic.example")]
    [InlineData("https://clinic.example:443", "https://clinic.example")]
    public void Origins_are_normalised(string configured, string expected) =>
        Assert.Equal([expected], SpaCors.ReadOrigins(Config(configured)));

    [Theory]
    [InlineData("*")]
    [InlineData("clinic.example")]
    [InlineData("ftp://clinic.example")]
    [InlineData("https://clinic.example/app")]
    [InlineData("https://clinic.example?x=1")]
    [InlineData("https://user@clinic.example")]
    public void Anything_but_an_origin_fails_at_start_up(string configured) =>
        Assert.Throws<InvalidOperationException>(() => SpaCors.ReadOrigins(Config(configured)));

    [Fact]
    public void No_origins_means_no_cross_origin_access() =>
        Assert.Empty(SpaCors.ReadOrigins(new ConfigurationBuilder().Build()));

    private static IConfiguration Config(string origin) => new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?> { [$"{SpaCors.SectionName}:0"] = origin })
        .Build();
}
