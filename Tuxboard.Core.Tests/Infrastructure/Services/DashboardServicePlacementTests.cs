using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Tuxboard.Core.Configuration;
using Tuxboard.Core.Data.Context;
using Tuxboard.Core.Domain.Entities;
using Tuxboard.Core.Infrastructure.Models;
using Tuxboard.Core.Infrastructure.Services;

namespace Tuxboard.Core.Tests.Infrastructure.Services;

/// <summary>
/// SaveWidgetPlacement: after a widget moves, the column it left is re-indexed (0..n-1),
/// and other columns in the previous row are left alone.
/// </summary>
public class DashboardServicePlacementTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly PlacementQueryCounter _counter = new();
    private readonly DbContextOptions<TuxDbContext<int>> _dbOptions;
    private readonly IOptions<TuxboardConfig> _config = Options.Create(new TuxboardConfig { Schema = "dbo" });

    private readonly Guid _rowA = Guid.NewGuid();
    private readonly Guid _rowB = Guid.NewGuid();
    private readonly Guid _p1 = Guid.NewGuid();
    private readonly Guid _p2 = Guid.NewGuid();
    private readonly Guid _p3 = Guid.NewGuid();
    private readonly Guid _q1 = Guid.NewGuid();
    private readonly Guid _q2 = Guid.NewGuid();

    public DashboardServicePlacementTests()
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
    /// Row A, column 0: P1 (0), P2 (1), P3 (2). Row A, column 1: Q1 (5), Q2 (7), deliberately
    /// not 0-based so a re-index of the wrong column shows. Row B is empty.
    /// </summary>
    private void Seed(TestTuxDbContext<int> ctx)
    {
        ctx.LayoutTypes.Add(new LayoutType { LayoutTypeId = 1, Title = "Two", Layout = "col-6/col-6" });
        var widget = new Widget { Name = "w", Title = "W", Description = "", ImageUrl = "", GroupName = "G" };
        ctx.Widgets.Add(widget);
        ctx.LayoutRows.AddRange(
            new LayoutRow { LayoutRowId = _rowA, LayoutTypeId = 1, RowIndex = 1 },
            new LayoutRow { LayoutRowId = _rowB, LayoutTypeId = 1, RowIndex = 2 });

        WidgetPlacement Place(Guid id, int column, int index) => new()
        {
            WidgetPlacementId = id, LayoutRowId = _rowA, WidgetId = widget.WidgetId,
            ColumnIndex = column, WidgetIndex = index
        };

        ctx.WidgetPlacements.AddRange(
            Place(_p1, 0, 0), Place(_p2, 0, 1), Place(_p3, 0, 2),
            Place(_q1, 1, 5), Place(_q2, 1, 7));
        ctx.SaveChanges();
    }

    /// <summary>Move P2 from row A, column 0 to row B, column 1 (a different column number).</summary>
    private PlacementParameter MoveP2ToRowBColumn1() => new()
    {
        PlacementId = _p2,
        PreviousLayoutRowId = _rowA,
        PreviousColumn = 0,
        CurrentLayoutRowId = _rowB,
        CurrentColumn = 1,
        PlacementList = new List<PlacementItem> { new() { PlacementId = _p2, Index = 0 } }
    };

    private void AssertReordered()
    {
        using var ctx = new TestTuxDbContext<int>(_dbOptions, _config);
        var byId = ctx.WidgetPlacements.AsNoTracking().ToDictionary(p => p.WidgetPlacementId);

        // The moved widget is in its new row and column.
        Assert.Equal(_rowB, byId[_p2].LayoutRowId);
        Assert.Equal(1, byId[_p2].ColumnIndex);
        Assert.Equal(0, byId[_p2].WidgetIndex);

        // The column it left is re-indexed with no gap.
        Assert.Equal(0, byId[_p1].WidgetIndex);
        Assert.Equal(1, byId[_p3].WidgetIndex);

        // The other column of the previous row is untouched.
        Assert.Equal(5, byId[_q1].WidgetIndex);
        Assert.Equal(7, byId[_q2].WidgetIndex);
    }

    [Fact]
    public void SaveWidgetPlacement_MoveToOtherColumn_ReindexesTheColumnItLeft()
    {
        using var ctx = new TestTuxDbContext<int>(_dbOptions, _config);
        var service = new DashboardService<int>(ctx, NullLogger<DashboardService<int>>.Instance);

        var result = service.SaveWidgetPlacement(MoveP2ToRowBColumn1());

        Assert.NotNull(result);
        AssertReordered();
    }

    [Fact]
    public async Task SaveWidgetPlacementAsync_MoveToOtherColumn_ReindexesTheColumnItLeft()
    {
        await using var ctx = new TestTuxDbContext<int>(_dbOptions, _config);
        var service = new DashboardService<int>(ctx, NullLogger<DashboardService<int>>.Instance);

        var result = await service.SaveWidgetPlacementAsync(MoveP2ToRowBColumn1(), TestContext.Current.CancellationToken);

        Assert.NotNull(result);
        AssertReordered();
    }

    /// <summary>
    /// Reorder column 0 of row A to P3, P1, P2. The placements in the list are loaded in one query,
    /// not one per item: one for the list, the returned placement as a split query (placement, settings,
    /// defaults: 3 commands), and one for the previous column.
    /// </summary>
    private PlacementParameter ReorderRowAColumn0() => new()
    {
        PlacementId = _p2,
        PreviousLayoutRowId = _rowA,
        PreviousColumn = 0,
        CurrentLayoutRowId = _rowA,
        CurrentColumn = 0,
        PlacementList = new List<PlacementItem>
        {
            new() { PlacementId = _p3, Index = 0 },
            new() { PlacementId = _p1, Index = 1 },
            new() { PlacementId = _p2, Index = 2 }
        }
    };

    private void AssertReorderedInColumn0(WidgetPlacement? result)
    {
        Assert.NotNull(result);
        Assert.Equal(_p2, result!.WidgetPlacementId);
        Assert.NotNull(result.Widget);
        Assert.Equal(5, _counter.PlacementQueries);

        using var ctx = new TestTuxDbContext<int>(_dbOptions, _config);
        var byId = ctx.WidgetPlacements.AsNoTracking().ToDictionary(p => p.WidgetPlacementId);
        Assert.Equal(0, byId[_p3].WidgetIndex);
        Assert.Equal(1, byId[_p1].WidgetIndex);
        Assert.Equal(2, byId[_p2].WidgetIndex);
        Assert.Equal(5, byId[_q1].WidgetIndex);
    }

    [Fact]
    public void SaveWidgetPlacement_Reorder_LoadsListedPlacementsInOneQuery()
    {
        using var ctx = new TestTuxDbContext<int>(_dbOptions, _config);
        var service = new DashboardService<int>(ctx, NullLogger<DashboardService<int>>.Instance);
        _counter.Reset();

        var result = service.SaveWidgetPlacement(ReorderRowAColumn0());

        AssertReorderedInColumn0(result);
    }

    [Fact]
    public async Task SaveWidgetPlacementAsync_Reorder_LoadsListedPlacementsInOneQuery()
    {
        await using var ctx = new TestTuxDbContext<int>(_dbOptions, _config);
        var service = new DashboardService<int>(ctx, NullLogger<DashboardService<int>>.Instance);
        _counter.Reset();

        var result = await service.SaveWidgetPlacementAsync(ReorderRowAColumn0(), TestContext.Current.CancellationToken);

        AssertReorderedInColumn0(result);
    }
}
