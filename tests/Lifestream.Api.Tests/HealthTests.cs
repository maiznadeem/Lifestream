using System.Net;
using Lifestream.Contracts;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Lifestream.Api.Tests;

public sealed class HealthTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _factory;

    public HealthTests(WebApplicationFactory<Program> factory) => _factory = factory;

    [Fact]
    public async Task Health_Healthz_Returns200_WithoutDatabase()
    {
        // No connection string is configured anywhere: the host must still start and answer.
        using var client = _factory.CreateClient();
        var configuration = _factory.Services.GetRequiredService<IConfiguration>();
        Assert.Null(configuration.GetConnectionString("Lifestream"));

        using var response = await client.GetAsync(ApiRoutes.Healthz, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    // The container's Data Protection key ring lives in its home folder and is lost at every restart, which is harmless only while
    // nothing protects data with it. Its two start-up warnings are filtered on that basis; this fails as soon as that stops being true.
    [Fact]
    public void DataProtection_IsUnused_AndItsStartupWarningsAreFiltered()
    {
        var configuration = _factory.Services.GetRequiredService<IConfiguration>();
        Assert.Equal("Error", configuration["Logging:LogLevel:Microsoft.AspNetCore.DataProtection"]);

        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "Lifestream.slnx")))
        {
            root = root.Parent;
        }

        Assert.NotNull(root);
        string[] users = ["IDataProtect", "AddDataProtection", "AddCookie", "Antiforgery", "AddSession", "AddDefaultTokenProviders", "ITimeLimitedDataProtector"];
        var api = Path.Combine(root.FullName, "src", "Lifestream.Api");
        var files = Directory.EnumerateFiles(api, "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
            .ToList();
        Assert.NotEmpty(files);
        var found = files.SelectMany(f => users.Where(File.ReadAllText(f).Contains).Select(u => $"{Path.GetRelativePath(api, f)}: {u}")).ToList();
        Assert.Empty(found);
    }
}
