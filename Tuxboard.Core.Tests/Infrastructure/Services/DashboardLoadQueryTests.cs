using System.Data.Common;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Tuxboard.Core.Configuration;
using Tuxboard.Core.Data.Context;
using Tuxboard.Core.Domain.Entities;
using Tuxboard.Core.Infrastructure.Services;

namespace Tuxboard.Core.Tests.Infrastructure.Services;

/// <summary>
/// DATA-003 (ENG-STD-PERF-001): loading a dashboard must fetch the widget placements for all
/// layout rows in one query, not one query per row, and save missing settings once.
/// </summary>
public class DashboardLoadQueryTests : IDisposable
{
    private const int UserId = 7;

    private readonly SqliteConnection _connection;
    private readonly PlacementQueryCounter _counter = new();
    private readonly DbContextOptions<TuxDbContext<int>> _dbOptions;
    private readonly IOptions<TuxboardConfig> _config = Options.Create(new TuxboardConfig { Schema = "dbo" });
    private readonly TuxboardConfig _tuxConfig = new();

    private Guid _row1;
    private Guid _row2;
    private Guid _row3;

    public DashboardLoadQueryTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();

        _dbOptions = new DbContextOptionsBuilder<TuxDbContext<int>>()
            .UseSqlite(_connection)
            .AddInterceptors(_counter)
            .Options;

        using var ctx = new TestTuxDbContext<int>(_dbOptions, _config);
        ctx.Database.EnsureCreated();
        Seed(ctx);
    }

    public void Dispose() => _connection.Dispose();

    /// <summary>
    /// One dashboard for <see cref="UserId"/> with three rows: two placements, one placement, none.
    /// The widget has one default and the placements have no settings, so the load must create three.
    /// </summary>
    private void Seed(TestTuxDbContext<int> ctx)
    {
        ctx.LayoutTypes.Add(new LayoutType { LayoutTypeId = 1, Title = "Three", Layout = "col-4/col-4/col-4" });

        var widget = new Widget { Name = "w", Title = "W", Description = "", ImageUrl = "", GroupName = "G" };
        widget.WidgetDefaults.Add(new WidgetDefault
        {
            SettingName = "title", SettingTitle = "Title", DefaultValue = "Default"
        });
        ctx.Widgets.Add(widget);
        ctx.SaveChanges();

        var service = new DashboardService<int>(ctx, NullLogger<DashboardService<int>>.Instance);
        var dashboard = service.CreateFromTemplate(null, UserId);
        var layout = dashboard.GetCurrentTab().Layouts.Single();

        _row1 = layout.LayoutRows.Single().LayoutRowId;
        _row2 = Guid.NewGuid();
        _row3 = Guid.NewGuid();
        ctx.LayoutRows.AddRange(
            new LayoutRow { LayoutRowId = _row2, LayoutId = layout.LayoutId, LayoutTypeId = 1, RowIndex = 2 },
            new LayoutRow { LayoutRowId = _row3, LayoutId = layout.LayoutId, LayoutTypeId = 1, RowIndex = 3 });

        ctx.WidgetPlacements.AddRange(
            new WidgetPlacement { LayoutRowId = _row1, WidgetId = widget.WidgetId, WidgetIndex = 0 },
            new WidgetPlacement { LayoutRowId = _row1, WidgetId = widget.WidgetId, WidgetIndex = 1 },
            new WidgetPlacement { LayoutRowId = _row2, WidgetId = widget.WidgetId, WidgetIndex = 0 });
        ctx.SaveChanges();
    }

    private (TestTuxDbContext<int> ctx, DashboardService<int> service) Arrange()
    {
        var ctx = new TestTuxDbContext<int>(_dbOptions, _config);
        _counter.Reset();
        return (ctx, new DashboardService<int>(ctx, NullLogger<DashboardService<int>>.Instance));
    }

    private void AssertLoaded(Dashboard<int>? dashboard)
    {
        Assert.NotNull(dashboard);
        var rows = dashboard!.Tabs.SelectMany(t => t.Layouts).SelectMany(l => l.LayoutRows)
            .ToDictionary(r => r.LayoutRowId);

        Assert.Equal(1, _counter.PlacementQueries);
        Assert.Equal(2, rows[_row1].WidgetPlacements.Count);
        Assert.Single(rows[_row2].WidgetPlacements);
        Assert.Empty(rows[_row3].WidgetPlacements);
        Assert.All(rows.Values, r => Assert.NotNull(r.LayoutType));
        Assert.All(rows.Values.SelectMany(r => r.WidgetPlacements),
            p => Assert.Single(p.WidgetSettings));

        using var verify = new TestTuxDbContext<int>(_dbOptions, _config);
        Assert.Equal(3, verify.WidgetSettings.Count());
    }

    [Fact]
    public void GetDashboardFor_LoadsAllRowPlacementsInOneQuery_AndSavesOnce()
    {
        var (ctx, service) = Arrange();
        using (ctx)
        {
            var dashboard = service.GetDashboardFor(_tuxConfig, UserId);

            Assert.Equal(1, ctx.SaveChangesCallCount);
            AssertLoaded(dashboard);
        }
    }

    [Fact]
    public async Task GetDashboardForAsync_LoadsAllRowPlacementsInOneQuery_AndSavesOnce()
    {
        var (ctx, service) = Arrange();
        await using (ctx)
        {
            var dashboard = await service.GetDashboardForAsync(_tuxConfig, UserId, TestContext.Current.CancellationToken);

            Assert.Equal(1, ctx.SaveChangesAsyncCallCount);
            AssertLoaded(dashboard);
        }
    }

    [Fact]
    public void GetDashboard_LoadsAllRowPlacementsInOneQuery_AndSavesOnce()
    {
        var (ctx, service) = Arrange();
        using (ctx)
        {
            var dashboard = service.GetDashboard(_tuxConfig);

            Assert.Equal(1, ctx.SaveChangesCallCount);
            AssertLoaded(dashboard);
        }
    }

    [Fact]
    public async Task GetDashboardAsync_LoadsAllRowPlacementsInOneQuery_AndSavesOnce()
    {
        var (ctx, service) = Arrange();
        await using (ctx)
        {
            var dashboard = await service.GetDashboardAsync(_tuxConfig, TestContext.Current.CancellationToken);

            Assert.Equal(1, ctx.SaveChangesAsyncCallCount);
            AssertLoaded(dashboard);
        }
    }

    /// <summary>Counts the SELECT commands that read the WidgetPlacement table.</summary>
    private sealed class PlacementQueryCounter : DbCommandInterceptor
    {
        public int PlacementQueries { get; private set; }

        public void Reset() => PlacementQueries = 0;

        private void Count(DbCommand command)
        {
            if (command.CommandText.TrimStart().StartsWith("SELECT", StringComparison.OrdinalIgnoreCase)
                && command.CommandText.Contains("FROM \"WidgetPlacement\"", StringComparison.Ordinal))
            {
                PlacementQueries++;
            }
        }

        public override InterceptionResult<DbDataReader> ReaderExecuting(DbCommand command,
            CommandEventData eventData, InterceptionResult<DbDataReader> result)
        {
            Count(command);
            return result;
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command,
            CommandEventData eventData, InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            Count(command);
            return ValueTask.FromResult(result);
        }
    }
}
