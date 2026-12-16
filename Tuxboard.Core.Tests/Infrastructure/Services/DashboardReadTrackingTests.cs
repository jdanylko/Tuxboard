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
/// DATA-001 (ENG-STD-PERF-001): read-only queries use AsNoTracking. The catalog reads and the
/// dashboard load must leave no Widget or LayoutType tracked by the context.
/// </summary>
public class DashboardReadTrackingTests : IDisposable
{
    private const int UserId = 3;
    private const int PlanId = 1;

    private readonly SqliteConnection _connection;
    private readonly DbContextOptions<TuxDbContext<int>> _dbOptions;
    private readonly IOptions<TuxboardConfig> _config = Options.Create(new TuxboardConfig { Schema = "dbo" });
    private Guid _widgetId;

    public DashboardReadTrackingTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();
        _dbOptions = new DbContextOptionsBuilder<TuxDbContext<int>>().UseSqlite(_connection).Options;

        using var ctx = new TestTuxDbContext<int>(_dbOptions, _config);
        ctx.Database.EnsureCreated();

        ctx.LayoutTypes.Add(new LayoutType { LayoutTypeId = 1, Title = "Three", Layout = "col-4/col-4/col-4" });
        var widget = new Widget { Name = "w", Title = "W", Description = "", ImageUrl = "", GroupName = "G" };
        widget.Plans.Add(new Plan { PlanId = PlanId, Title = "Basic" });
        ctx.Widgets.Add(widget);
        ctx.SaveChanges();
        _widgetId = widget.WidgetId;

        var service = new DashboardService<int>(ctx, NullLogger<DashboardService<int>>.Instance);
        var dashboard = service.CreateFromTemplate(null, UserId);
        ctx.WidgetPlacements.Add(new WidgetPlacement
        {
            LayoutRowId = dashboard.GetCurrentTab().Layouts.Single().LayoutRows.Single().LayoutRowId,
            WidgetId = _widgetId
        });
        ctx.SaveChanges();
    }

    public void Dispose() => _connection.Dispose();

    private static void AssertNoCatalogTracked(DbContext ctx) =>
        Assert.DoesNotContain(ctx.ChangeTracker.Entries(), e => e.Entity is Widget or LayoutType);

    private (TestTuxDbContext<int> ctx, DashboardService<int> service) Arrange()
    {
        var ctx = new TestTuxDbContext<int>(_dbOptions, _config);
        return (ctx, new DashboardService<int>(ctx, NullLogger<DashboardService<int>>.Instance));
    }

    [Fact]
    public void CatalogReads_TrackNothing()
    {
        var (ctx, service) = Arrange();
        using (ctx)
        {
            Assert.NotNull(service.GetWidget(_widgetId));
            Assert.Single(service.GetWidgets());
            Assert.Single(service.GetWidgetsFor(PlanId));
            Assert.Single(service.GetLayoutTypes());

            AssertNoCatalogTracked(ctx);
        }
    }

    [Fact]
    public async Task CatalogReadsAsync_TrackNothing()
    {
        var (ctx, service) = Arrange();
        await using (ctx)
        {
            var token = TestContext.Current.CancellationToken;
            Assert.NotNull(await service.GetWidgetAsync(_widgetId, token));
            Assert.Single(await service.GetWidgetsAsync(token));
            Assert.Single(await service.GetWidgetsForAsync(PlanId, token));
            Assert.Single(await service.GetLayoutTypesAsync(token));

            AssertNoCatalogTracked(ctx);
        }
    }

    [Fact]
    public void DashboardLoad_TracksNoLayoutTypes()
    {
        var (ctx, service) = Arrange();
        using (ctx)
        {
            var dashboard = service.GetDashboardFor(new TuxboardConfig(), UserId);

            Assert.NotNull(dashboard);
            Assert.All(dashboard!.Tabs.SelectMany(t => t.Layouts).SelectMany(l => l.LayoutRows),
                r => Assert.NotNull(r.LayoutType));
            AssertNoCatalogTracked(ctx);
        }
    }

    [Fact]
    public async Task DashboardLoadAsync_TracksNoLayoutTypes()
    {
        var (ctx, service) = Arrange();
        await using (ctx)
        {
            var dashboard = await service.GetDashboardForAsync(new TuxboardConfig(), UserId, TestContext.Current.CancellationToken);

            Assert.NotNull(dashboard);
            AssertNoCatalogTracked(ctx);
        }
    }

    /// <summary>
    /// AddWidgetToTab attaches the widget it loads to the new placement, so that lookup must stay
    /// tracked: an untracked widget would be inserted a second time.
    /// </summary>
    [Fact]
    public void AddWidgetToTab_StillWorksWithTheTrackedWidgetLookup()
    {
        var (ctx, service) = Arrange();
        using (ctx)
        {
            var tabId = ctx.DashboardTabs.AsNoTracking().Single().TabId;

            var response = service.AddWidgetToTab(tabId, _widgetId);

            Assert.True(response.Success);
            Assert.Single(ctx.Widgets.AsNoTracking());
        }
    }
}
