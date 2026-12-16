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
/// Loading a dashboard creates the widget settings a placement is missing. Two loads at once could
/// both insert the same setting. A unique index on (WidgetPlacementId, WidgetDefaultId) now stops the
/// second insert, and the load that loses the race re-reads the winner's settings instead of failing.
/// </summary>
public class WidgetSettingRaceTests : IDisposable
{
    private const int UserId = 5;

    private readonly SqliteConnection _connection;
    private readonly DbContextOptions<TuxDbContext<int>> _dbOptions;
    private readonly IOptions<TuxboardConfig> _config = Options.Create(new TuxboardConfig { Schema = "dbo" });
    private readonly TuxboardConfig _tuxConfig = new();

    private Guid _placementId;
    private Guid _defaultId;

    public WidgetSettingRaceTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();
        _dbOptions = new DbContextOptionsBuilder<TuxDbContext<int>>().UseSqlite(_connection).Options;

        using var ctx = new TestTuxDbContext<int>(_dbOptions, _config);
        ctx.Database.EnsureCreated();

        ctx.LayoutTypes.Add(new LayoutType { LayoutTypeId = 1, Title = "Three", Layout = "col-4/col-4/col-4" });
        var widget = new Widget { Name = "w", Title = "W", Description = "", ImageUrl = "", GroupName = "G" };
        var widgetDefault = new WidgetDefault { SettingName = "title", SettingTitle = "Title", DefaultValue = "Default" };
        widget.WidgetDefaults.Add(widgetDefault);
        ctx.Widgets.Add(widget);
        ctx.SaveChanges();
        _defaultId = widgetDefault.WidgetDefaultId;

        // A placement with no settings, as a dashboard created from a template has.
        var service = new DashboardService<int>(ctx, NullLogger<DashboardService<int>>.Instance);
        var dashboard = service.CreateFromTemplate(null, UserId);
        var placement = new WidgetPlacement
        {
            LayoutRowId = dashboard.GetCurrentTab().Layouts.Single().LayoutRows.Single().LayoutRowId,
            WidgetId = widget.WidgetId
        };
        ctx.WidgetPlacements.Add(placement);
        ctx.SaveChanges();
        _placementId = placement.WidgetPlacementId;
    }

    public void Dispose() => _connection.Dispose();

    /// <summary>Another request saves the missing setting first, with its own value.</summary>
    private void ConcurrentLoadWins()
    {
        using var other = new TestTuxDbContext<int>(_dbOptions, _config);
        other.WidgetSettings.Add(new WidgetSetting
        {
            WidgetPlacementId = _placementId, WidgetDefaultId = _defaultId, Value = "Winner"
        });
        other.SaveChanges();
    }

    private void AssertOneSettingFromTheWinner(Dashboard<int>? dashboard)
    {
        Assert.NotNull(dashboard);
        var placement = dashboard!.Tabs.SelectMany(t => t.Layouts).SelectMany(l => l.LayoutRows)
            .SelectMany(r => r.WidgetPlacements).Single();
        var setting = Assert.Single(placement.WidgetSettings);
        Assert.Equal("Winner", setting.Value);

        using var verify = new TestTuxDbContext<int>(_dbOptions, _config);
        Assert.Single(verify.WidgetSettings.AsNoTracking().Where(s => s.WidgetPlacementId == _placementId));
    }

    [Fact]
    public void GetDashboardFor_WhenAConcurrentLoadSavesTheSettingFirst_KeepsOneSetting()
    {
        using var ctx = new TestTuxDbContext<int>(_dbOptions, _config) { BeforeFirstSave = ConcurrentLoadWins };
        var service = new DashboardService<int>(ctx, NullLogger<DashboardService<int>>.Instance);

        var dashboard = service.GetDashboardFor(_tuxConfig, UserId);

        AssertOneSettingFromTheWinner(dashboard);
    }

    [Fact]
    public async Task GetDashboardForAsync_WhenAConcurrentLoadSavesTheSettingFirst_KeepsOneSetting()
    {
        await using var ctx = new TestTuxDbContext<int>(_dbOptions, _config) { BeforeFirstSave = ConcurrentLoadWins };
        var service = new DashboardService<int>(ctx, NullLogger<DashboardService<int>>.Instance);

        var dashboard = await service.GetDashboardForAsync(_tuxConfig, UserId, TestContext.Current.CancellationToken);

        AssertOneSettingFromTheWinner(dashboard);
    }

    [Fact]
    public void Model_HasAUniqueIndexOnPlacementAndDefault()
    {
        using var ctx = new TestTuxDbContext<int>(_dbOptions, _config);

        var index = Assert.Single(ctx.Model.FindEntityType(typeof(WidgetSetting))!.GetIndexes(), i => i.IsUnique);
        Assert.Equal(
            new[] { nameof(WidgetSetting.WidgetPlacementId), nameof(WidgetSetting.WidgetDefaultId) },
            index.Properties.Select(p => p.Name));
    }
}
