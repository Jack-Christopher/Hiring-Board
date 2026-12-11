using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using WebApplication1.Data;

namespace WebApplication1.Tests;

public class PublicBoardTests : IClassFixture<HiringApiFactory>
{
    private readonly HiringApiFactory _factory;

    public PublicBoardTests(HiringApiFactory factory) => _factory = factory;

    [Fact]
    public async Task Anonymous_board_returns_ok_and_apply_without_a_token_does_not()
    {
        var client = _factory.CreateClient();

        var board = await client.GetAsync("/Jobs");
        var apply = await client.PostAsJsonAsync("/api/v1/applications", new { jobPostingId = 1 });

        Assert.Equal(HttpStatusCode.OK, board.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, apply.StatusCode);
    }
}

public sealed class HiringApiFactory : WebApplicationFactory<Program>
{
    private readonly SqliteConnection _connection = new("Data Source=:memory:");

    public HiringApiFactory()
    {
        _connection.Open();
        Environment.SetEnvironmentVariable("RabbitMQ__Host", "");
        Environment.SetEnvironmentVariable("ConnectionStrings__Redis", "");
        Environment.SetEnvironmentVariable("Telemetry__Console", "false");
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.ConfigureServices(services =>
        {
            var remove = services.Where(descriptor =>
                descriptor.ServiceType == typeof(DbContextOptions<AppDbContext>)
                || descriptor.ServiceType == typeof(DbContextOptions)
                || descriptor.ServiceType == typeof(AppDbContext)
                || descriptor.ServiceType == typeof(IDbContextOptionsConfiguration<AppDbContext>)).ToList();
            foreach (var descriptor in remove)
                services.Remove(descriptor);

            services.AddDbContext<AppDbContext>(options => options.UseSqlite(_connection));
        });
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        _connection.Dispose();
    }
}
