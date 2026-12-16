using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Tuxboard.Core.Configuration;
using Tuxboard.Core.Data.Context;
using Tuxboard.Core.Domain.Entities;
using Tuxboard.Core.Infrastructure.Services;

namespace Tuxboard.Core.Tests.Infrastructure.Services;

/// <summary>
/// ACC-003: GetDashboard / GetDashboardAsync serve the anonymous dashboard (no user ID). They must never
/// return a user's personal dashboard, even when that is the first dashboard in the table.
/// </summary>
public class AnonymousDashboardTests : IDisposable
{
    private const int UserId = 9;

    private readonly SqliteConnection _connection;
    private readonly DbContextOptions<TuxDbContext<int>> _dbOptions;
    private readonly IOptions<TuxboardConfig> _config = Options.Create(new TuxboardConfig { Schema = "dbo" });
    private readonly TuxboardConfig _tuxConfig = new();

    public AnonymousDashboardTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();
        _dbOptions = new DbContextOptionsBuilder<TuxDbContext<int>>().UseSqlite(_connection).Options;

        using var ctx = new TestTuxDbContext<int>(_dbOptions, _config);
        ctx.Database.EnsureCreated();
        ctx.LayoutTypes.Add(new LayoutType { LayoutTypeId = 1, Title = "Three", Layout = "col-4/col-4/col-4" });
        ctx.SaveChanges();

        // The user's dashboard is created first, so it is the first row in the table.
        Service(ctx).CreateFromTemplate(null, UserId);
    }

    public void Dispose() => _connection.Dispose();

    private static DashboardService<int> Service(TestTuxDbContext<int> ctx) =>
        new(ctx, NullLogger<DashboardService<int>>.Instance);

    private TestTuxDbContext<int> Context() => new(_dbOptions, _config);

    private void AddAnonymousDashboard()
    {
        using var ctx = Context();
        Service(ctx).CreateFromTemplate(null, null);
    }

    [Fact]
    public void GetDashboard_WithUserAndAnonymousDashboards_ReturnsTheAnonymousOne()
    {
        AddAnonymousDashboard();
        using var ctx = Context();

        var dashboard = Service(ctx).GetDashboard(_tuxConfig);

        Assert.NotNull(dashboard);
        Assert.Null(dashboard!.UserId);
    }

    [Fact]
    public async Task GetDashboardAsync_WithUserAndAnonymousDashboards_ReturnsTheAnonymousOne()
    {
        AddAnonymousDashboard();
        await using var ctx = Context();

        var dashboard = await Service(ctx).GetDashboardAsync(_tuxConfig, TestContext.Current.CancellationToken);

        Assert.NotNull(dashboard);
        Assert.Null(dashboard!.UserId);
    }

    [Fact]
    public void GetDashboard_WithOnlyUserDashboards_ReturnsNull()
    {
        using var ctx = Context();

        Assert.Null(Service(ctx).GetDashboard(_tuxConfig));
    }

    /// <summary>
    /// With only user dashboards present, the async load creates the anonymous dashboard, as it does
    /// for an empty table, instead of serving the user's.
    /// </summary>
    [Fact]
    public async Task GetDashboardAsync_WithOnlyUserDashboards_CreatesAnAnonymousDashboard()
    {
        await using var ctx = Context();

        var dashboard = await Service(ctx).GetDashboardAsync(_tuxConfig, TestContext.Current.CancellationToken);

        Assert.NotNull(dashboard);
        Assert.Null(dashboard!.UserId);
        await using var verify = Context();
        Assert.Equal(2, await verify.Dashboards.CountAsync(TestContext.Current.CancellationToken));
        Assert.Equal(1, await verify.Dashboards.CountAsync(d => d.UserId == UserId, TestContext.Current.CancellationToken));
    }
}
