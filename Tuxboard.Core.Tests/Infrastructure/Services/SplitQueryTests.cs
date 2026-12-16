using System.Data.Common;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Options;
using Tuxboard.Core.Configuration;
using Tuxboard.Core.Data.Context;
using Tuxboard.Core.Data.Extensions;
using Tuxboard.Core.Domain.Entities;

namespace Tuxboard.Core.Tests.Infrastructure.Services;

/// <summary>
/// DATA-006 (ENG-STD-PERF-001): queries that include two sibling collections run as split queries,
/// so the result is not settings x defaults (or default widgets x layout rows) rows.
/// A split query that limits rows must also be ordered, or its separate queries can pick different
/// root rows: the context here throws on EF's warning for that.
/// </summary>
public class SplitQueryTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly CommandCounter _commands = new();
    private readonly DbContextOptions<TuxDbContext<int>> _dbOptions;
    private readonly IOptions<TuxboardConfig> _config = Options.Create(new TuxboardConfig { Schema = "dbo" });

    private Guid _placementId;
    private Guid _rowId;
    private Guid _defaultDashboardId;

    public SplitQueryTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();
        _dbOptions = new DbContextOptionsBuilder<TuxDbContext<int>>()
            .UseSqlite(_connection)
            .AddInterceptors(_commands)
            .ConfigureWarnings(w => w.Throw(CoreEventId.RowLimitingOperationWithoutOrderByWarning))
            .Options;

        using var ctx = new TestTuxDbContext<int>(_dbOptions, _config);
        ctx.Database.EnsureCreated();
        Seed(ctx);
    }

    public void Dispose() => _connection.Dispose();

    /// <summary>A placement with two settings on a widget with two defaults, and a template with one row and one widget.</summary>
    private void Seed(TestTuxDbContext<int> ctx)
    {
        ctx.LayoutTypes.Add(new LayoutType { LayoutTypeId = 1, Title = "One", Layout = "col-12" });
        var widget = new Widget { Name = "w", Title = "W", Description = "", ImageUrl = "", GroupName = "G" };
        var d1 = new WidgetDefault { SettingName = "a", SettingTitle = "A", DefaultValue = "1" };
        var d2 = new WidgetDefault { SettingName = "b", SettingTitle = "B", DefaultValue = "2" };
        widget.WidgetDefaults.Add(d1);
        widget.WidgetDefaults.Add(d2);
        ctx.Widgets.Add(widget);

        var layout = new Layout { LayoutIndex = 1 };
        var row = new LayoutRow { LayoutTypeId = 1, RowIndex = 1 };
        layout.LayoutRows.Add(row);
        ctx.Layouts.Add(layout);
        ctx.SaveChanges();
        _rowId = row.LayoutRowId;

        var placement = new WidgetPlacement { LayoutRowId = row.LayoutRowId, WidgetId = widget.WidgetId };
        placement.WidgetSettings.Add(new WidgetSetting { WidgetDefaultId = d1.WidgetDefaultId, Value = "x" });
        placement.WidgetSettings.Add(new WidgetSetting { WidgetDefaultId = d2.WidgetDefaultId, Value = "y" });
        ctx.WidgetPlacements.Add(placement);

        var template = new DashboardDefault { LayoutId = layout.LayoutId };
        template.DashboardDefaultWidgets.Add(new DashboardDefaultWidget
            { WidgetId = widget.WidgetId, LayoutRowId = row.LayoutRowId });
        ctx.DashboardDefaults.Add(template);
        ctx.SaveChanges();

        _placementId = placement.WidgetPlacementId;
        _defaultDashboardId = template.DefaultId;
    }

    private TestTuxDbContext<int> Context()
    {
        var ctx = new TestTuxDbContext<int>(_dbOptions, _config);
        _commands.Reset();
        return ctx;
    }

    [Fact]
    public void GetWidgetPlacement_RunsAsSplitQuery()
    {
        using var ctx = Context();

        var placement = ctx.GetWidgetPlacement(_placementId);

        Assert.Equal(2, placement!.WidgetSettings.Count);
        Assert.Equal(2, placement.Widget.WidgetDefaults.Count);
        Assert.True(_commands.Count > 1, $"expected a split query, got {_commands.Count} command(s)");
    }

    [Fact]
    public async Task GetWidgetPlacementAsync_RunsAsSplitQuery()
    {
        await using var ctx = Context();

        var placement = await ctx.GetWidgetPlacementAsync(_placementId, TestContext.Current.CancellationToken);

        Assert.Equal(2, placement!.WidgetSettings.Count);
        Assert.True(_commands.Count > 1, $"expected a split query, got {_commands.Count} command(s)");
    }

    [Fact]
    public void GetPlacementsByLayoutRows_RunsAsSplitQuery()
    {
        using var ctx = Context();

        var placements = ctx.GetPlacementsByLayoutRows(new[] { _rowId });

        Assert.Equal(2, Assert.Single(placements).WidgetSettings.Count);
        Assert.True(_commands.Count > 1, $"expected a split query, got {_commands.Count} command(s)");
    }

    [Fact]
    public void DashboardDefaultQueries_RunAsSplitQueries_AndAreOrdered()
    {
        using var ctx = Context();

        var byId = ctx.GetDashboardDefault(_defaultDashboardId);
        Assert.Single(byId!.DashboardDefaultWidgets);
        Assert.Single(byId.Layout.LayoutRows);
        Assert.True(_commands.Count > 1, $"expected a split query, got {_commands.Count} command(s)");

        // FirstOrDefault with no key: must be ordered, or the warning configured above throws.
        var template = ctx.GetDashboardTemplateFor();
        Assert.NotNull(template);
        Assert.NotNull(ctx.GetDashboardTemplateFor(planId: 0));
    }

    [Fact]
    public async Task DashboardDefaultQueriesAsync_RunAsSplitQueries_AndAreOrdered()
    {
        await using var ctx = Context();
        var token = TestContext.Current.CancellationToken;

        Assert.NotNull(await ctx.GetDashboardDefaultAsync(_defaultDashboardId, token));
        Assert.True(_commands.Count > 1, $"expected a split query, got {_commands.Count} command(s)");
        Assert.NotNull(await ctx.GetDashboardTemplateForAsync(token: token));
    }

    /// <summary>Counts every reader command.</summary>
    private sealed class CommandCounter : DbCommandInterceptor
    {
        public int Count { get; private set; }

        public void Reset() => Count = 0;

        public override InterceptionResult<DbDataReader> ReaderExecuting(DbCommand command,
            CommandEventData eventData, InterceptionResult<DbDataReader> result)
        {
            Count++;
            return result;
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command,
            CommandEventData eventData, InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            Count++;
            return ValueTask.FromResult(result);
        }
    }
}
