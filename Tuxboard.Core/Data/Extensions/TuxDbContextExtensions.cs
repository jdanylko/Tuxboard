using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Tuxboard.Core.Data.Context;
using Tuxboard.Core.Domain.Entities;

namespace Tuxboard.Core.Data.Extensions;

/// <summary>
/// Extension methods for the Tuxboard DbContext
/// </summary>
public static class TuxDbContextExtensions
{
    #region Synchronous

    /// <summary>
    /// Get a widget by ID synchronously
    /// </summary>
    /// <param name="context"><see cref="ITuxDbContext"/></param>
    /// <param name="widgetId">Widget ID</param>
    /// <returns><see cref="Widget"/></returns>
    public static Widget? GetWidget(this ITuxDbContext context, Guid widgetId)
    {
        return context.Widgets
            .Include(w => w.WidgetDefaults)
            .FirstOrDefault(r => r.WidgetId == widgetId);
    }

    /// <summary>
    /// Get a Layout by tab ID synchronously
    /// </summary>
    /// <param name="context"><see cref="ITuxDbContext"/></param>
    /// <param name="tabId">Dashboard Tab ID</param>
    /// <returns><see cref="Layout"/></returns>
    public static Layout? GetLayoutForTab(this ITuxDbContext context, Guid tabId)
    {
        return context.Layouts
            .Include(e => e.LayoutRows)
                .ThenInclude(e => e.LayoutType)
            .Include(e => e.LayoutRows)
                .ThenInclude(e => e.WidgetPlacements)
            .AsNoTracking()
            .FirstOrDefault(r => r.TabId == tabId);
    }

    /// <summary>
    /// Get Widget Placements by layout synchronously.
    /// </summary>
    /// <param name="context"><see cref="ITuxDbContext"/></param>
    /// <param name="layoutId">Layout ID</param>
    /// <returns><see cref="List{WidgetPlacement}"/></returns>
    public static List<WidgetPlacement> GetPlacementsByLayout(this ITuxDbContext context, Guid layoutId)
    {
        return context.WidgetPlacements.Where(r => r.LayoutRowId == layoutId)
            .ToList();
    }

    /// <summary>
    /// Get a default dashboard by ID synchronously.
    /// </summary>
    /// <param name="context"><see cref="ITuxDbContext"/></param>
    /// <param name="id">Dashboard Default ID</param>
    /// <returns><see cref="DashboardDefault"/></returns>
    public static DashboardDefault? GetDashboardDefault(this ITuxDbContext context, Guid id)
    {
        return context.DashboardDefaults
            .Include(e => e.DashboardDefaultWidgets)
                .ThenInclude(e => e.Widget)
            .Include(e => e.Layout)
                .ThenInclude(f => f.LayoutRows)
            .AsSplitQuery()
            .FirstOrDefault(e => e.DefaultId == id);
    }

    /// <summary>
    /// Get a default dashboard by plan ID synchronously.
    /// </summary>
    /// <param name="context"><see cref="ITuxDbContext"/></param>
    /// <param name="planId">Plan ID</param>
    /// <returns><see cref="DashboardDefault"/></returns>
    public static DashboardDefault? GetDashboardTemplateFor(this ITuxDbContext context, int planId = 0)
    {
        var layoutTypes = context.LayoutTypes.AsNoTracking().ToDictionary(e => e.LayoutTypeId);

        var query = context.DashboardDefaults
            .Include(dt => dt.DashboardDefaultWidgets)
                .ThenInclude(ddw => ddw.Widget)
            .Include(tab => tab.Layout)
                .ThenInclude(lo => lo.LayoutRows)
            .AsSplitQuery()
            .Where(y => !y.Layout.TabId.HasValue)
            .OrderBy(y => y.DefaultId)
            .AsNoTracking();

        var result = planId > 0
            ? query.FirstOrDefault(e => e.PlanId == planId)
            : query.FirstOrDefault();

        if (result is null)
            return null;

        var layout = result.Layout;
        foreach (var row in layout.LayoutRows)
        {
            if (layoutTypes.TryGetValue(row.LayoutTypeId, out var lt))
                row.LayoutType = lt;
        }

        return result;
    }

    /// <summary>
    /// Get the Widget Placements by a LayoutRow ID synchronously.
    /// </summary>
    /// <param name="context"><see cref="ITuxDbContext"/></param>
    /// <param name="layoutRowId">Layout Row ID</param>
    /// <returns><see cref="List{WidgetPlacement}"/></returns>
    public static List<WidgetPlacement> GetPlacementsByLayoutRow(this ITuxDbContext context,
        Guid layoutRowId)
    {
        var placements = context.WidgetPlacements
            .Include(e => e.WidgetSettings)
            .Include(e => e.Widget)
                .ThenInclude(w => w.WidgetDefaults)
            .AsSplitQuery()
            .AsNoTracking()
            .Where(r => r.LayoutRowId == layoutRowId)
            .ToList();

        return context.UpdateMissingSettings(placements);
    }

    /// <summary>
    /// Get the Widget Placements for several LayoutRows in one query synchronously (DATA-003: avoids a query per row).
    /// Missing settings are created and saved once for the whole set.
    /// </summary>
    /// <param name="context"><see cref="ITuxDbContext"/></param>
    /// <param name="layoutRowIds">Layout Row IDs</param>
    /// <returns><see cref="List{WidgetPlacement}"/></returns>
    public static List<WidgetPlacement> GetPlacementsByLayoutRows(this ITuxDbContext context,
        IReadOnlyCollection<Guid> layoutRowIds)
    {
        if (layoutRowIds.Count == 0)
            return new List<WidgetPlacement>();

        var placements = context.WidgetPlacements
            .Include(e => e.WidgetSettings)
            .Include(e => e.Widget)
                .ThenInclude(w => w.WidgetDefaults)
            .AsSplitQuery()
            .AsNoTracking()
            .Where(r => layoutRowIds.Contains(r.LayoutRowId))
            .ToList();

        return context.UpdateMissingSettings(placements);
    }

    /// <summary>
    /// Return a Layout by ID synchronously
    /// </summary>
    /// <param name="context"><see cref="ITuxDbContext"/></param>
    /// <param name="layoutId">Layout ID</param>
    /// <returns><see cref="Layout"/></returns>
    public static Layout? GetLayout(this ITuxDbContext context, Guid layoutId)
    {
        var layout = context.Layouts
            .Include(lo => lo.LayoutRows)
                .ThenInclude(row => row.WidgetPlacements)
                    .ThenInclude(wp => wp.Widget)
                        .ThenInclude(w => w.WidgetDefaults)
            .AsNoTracking()
            .FirstOrDefault(e => e.LayoutId == layoutId);

        if (layout is null)
            return null;

        var layoutTypes = context.LayoutTypes.AsNoTracking().ToDictionary(e => e.LayoutTypeId);
        foreach (var row in layout.LayoutRows)
        {
            if (layoutTypes.TryGetValue(row.LayoutTypeId, out var lt))
                row.LayoutType = lt;
        }

        return layout;
    }

    /// <summary>
    /// Get all widget placements by a dashboard tab synchronously
    /// </summary>
    /// <param name="context"><see cref="ITuxDbContext"/></param>
    /// <param name="tab"><see cref="DashboardTab"/></param>
    /// <returns><see cref="List{WidgetPlacement}"/></returns>
    public static List<WidgetPlacement> GetWidgetsForTab(this ITuxDbContext context, 
        DashboardTab tab) 
        => GetWidgetsForTab(context, tab.TabId);

    /// <summary>
    /// Get all widget placements by a dashboard tab ID synchronously
    /// </summary>
    /// <param name="context"><see cref="ITuxDbContext"/></param>
    /// <param name="tabId">Dashboard Tab ID</param>
    /// <returns><see cref="List{WidgetPlacement}"/></returns>
    public static List<WidgetPlacement> GetWidgetsForTab(this ITuxDbContext context, Guid tabId)
    {
        var placements = context.WidgetPlacements
            .Include(e => e.WidgetSettings)
            .Include(e => e.Widget)
                .ThenInclude(w => w.WidgetDefaults)
            .AsSplitQuery()
            .AsNoTracking().Where(r => r.LayoutRow.Layout != null && r.LayoutRow.Layout.TabId == tabId)
            .ToList();

        return context.UpdateMissingSettings(placements);
    }

    /// <summary>
    /// Get a Widget Placement by ID synchronously.
    /// </summary>
    /// <param name="context"><see cref="ITuxDbContext"/></param>
    /// <param name="widgetPlacementId">Widget Placement ID</param>
    /// <returns><see cref="WidgetPlacement"/></returns>
    public static WidgetPlacement? GetWidgetPlacement(this ITuxDbContext context, Guid widgetPlacementId)
    {
        return context.WidgetPlacements
            .Include(e => e.WidgetSettings)
            .Include(e => e.Widget)
                .ThenInclude(w => w.WidgetDefaults)
            .AsSplitQuery()
            .FirstOrDefault(r => r.WidgetPlacementId == widgetPlacementId);
    }

    /// <summary>
    /// How many times a load tries to save the settings its placements are missing before giving up.
    /// </summary>
    private const int MissingSettingsSaveAttempts = 3;

    /// <summary>
    /// Creates and saves the settings the placements are missing. Two requests loading the same dashboard
    /// can both try to insert the same setting; the unique index on (WidgetPlacementId, WidgetDefaultId)
    /// rejects the second insert. The request that loses drops its own settings, re-reads the stored ones
    /// and tries again, so both requests end up with the same single row per default.
    /// </summary>
    private static List<WidgetPlacement> UpdateMissingSettings(this ITuxDbContext context, List<WidgetPlacement> placements)
    {
        for (var attempt = 1; ; attempt++)
        {
            var added = AddMissingSettings(context, placements);
            if (added.Count == 0) return placements;

            try
            {
                context.SaveChanges();
                return placements;
            }
            catch (DbUpdateException) when (attempt < MissingSettingsSaveAttempts)
            {
                DiscardAddedSettings(context, added);
                var placementIds = added.Select(a => a.WidgetPlacementId).Distinct().ToList();
                var stored = context.WidgetSettings
                    .AsNoTracking()
                    .Where(s => placementIds.Contains(s.WidgetPlacementId))
                    .ToList();
                ReplaceSettings(placements, placementIds, stored);
            }
        }
    }

    /// <summary>
    /// Fills each placement's missing settings in memory and stages them for insert. Returns the staged settings.
    /// </summary>
    private static List<WidgetSetting> AddMissingSettings(ITuxDbContext context, List<WidgetPlacement> placements)
    {
        var added = new List<WidgetSetting>();
        foreach (var placement in placements)
        {
            placement.UpdateWidgetSettings();
            foreach (var setting in placement.WidgetSettings.Where(e => e.WidgetSettingId == Guid.Empty))
            {
                context.WidgetSettings.Add(setting);
                added.Add(setting);
            }
        }
        return added;
    }

    /// <summary>Stops tracking the settings a failed save tried to insert.</summary>
    private static void DiscardAddedSettings(ITuxDbContext context, List<WidgetSetting> added)
    {
        var addedSet = new HashSet<WidgetSetting>(added, ReferenceEqualityComparer.Instance);
        foreach (var entry in context.ChangeTracker.Entries<WidgetSetting>()
                     .Where(e => e.State == EntityState.Added && addedSet.Contains(e.Entity))
                     .ToList())
        {
            entry.State = EntityState.Detached;
        }
    }

    /// <summary>
    /// Replaces the settings of the placements that had settings staged with the rows now stored.
    /// </summary>
    private static void ReplaceSettings(List<WidgetPlacement> placements, List<Guid> placementIds,
        List<WidgetSetting> stored)
    {
        var storedByPlacement = stored.ToLookup(s => s.WidgetPlacementId);
        foreach (var placement in placements.Where(p => placementIds.Contains(p.WidgetPlacementId)))
        {
            placement.WidgetSettings.Clear();
            foreach (var setting in storedByPlacement[placement.WidgetPlacementId])
                placement.WidgetSettings.Add(setting);
        }
    }

    #endregion

    #region Asynchronous

    /// <summary>
    /// Get a widget by ID asynchronously
    /// </summary>
    /// <param name="context"><see cref="ITuxDbContext"/></param>
    /// <param name="widgetId">Widget ID</param>
    /// <param name="token"><see cref="CancellationToken"/> (optional)</param>
    /// <returns><see cref="Widget"/></returns>
    public static Task<Widget?> GetWidgetAsync(this ITuxDbContext context, Guid widgetId, CancellationToken token = default) =>
        context.Widgets
            .Include(w => w.WidgetDefaults)
            .FirstOrDefaultAsync(r => r.WidgetId == widgetId, cancellationToken: token);

    /// <summary>
    /// Get Widget Placements by layout asynchronously.
    /// </summary>
    /// <param name="context"><see cref="ITuxDbContext"/></param>
    /// <param name="layoutId">Layout ID</param>
    /// <param name="token"><see cref="CancellationToken"/> (optional)</param>
    /// <returns><see cref="List{WidgetPlacement}"/></returns>
    public static Task<List<WidgetPlacement>> GetPlacementsByLayoutAsync(this ITuxDbContext context,
        Guid layoutId, CancellationToken token = default) =>
        context.WidgetPlacements.Where(r => r.LayoutRowId == layoutId)
            .ToListAsync(cancellationToken: token);

    /// <summary>
    /// Get a default dashboard by ID asynchronously.
    /// </summary>
    /// <param name="context"><see cref="ITuxDbContext"/></param>
    /// <param name="id">Dashboard Default ID</param>
    /// <param name="token"><see cref="CancellationToken"/> (optional)</param>
    /// <returns><see cref="DashboardDefault"/></returns>
    public static async Task<DashboardDefault?> GetDashboardDefaultAsync(this ITuxDbContext context, Guid id,
        CancellationToken token = default)
    {
        return await context.DashboardDefaults
            .Include(e => e.DashboardDefaultWidgets)
                .ThenInclude(e => e.Widget)
            .Include(e => e.Layout)
                .ThenInclude(f => f.LayoutRows)
            .AsSplitQuery()
            .FirstOrDefaultAsync(e => e.DefaultId == id, cancellationToken: token);
    }

    /// <summary>
    /// Get a default dashboard by plan ID asynchronously.
    /// </summary>
    /// <param name="context"><see cref="ITuxDbContext"/></param>
    /// <param name="planId">Plan ID</param>
    /// <param name="token"><see cref="CancellationToken"/> (optional)</param>
    /// <returns><see cref="DashboardDefault"/></returns>
    public static async Task<DashboardDefault?> GetDashboardTemplateForAsync(this ITuxDbContext context,
        int planId = 0, CancellationToken token = default)
    {
        var layoutTypes = await context.LayoutTypes.AsNoTracking().ToDictionaryAsync(e => e.LayoutTypeId, cancellationToken: token);

        var query = context.DashboardDefaults
            .Include(dt => dt.DashboardDefaultWidgets)
                .ThenInclude(ddw => ddw.Widget)
            .Include(tab => tab.Layout)
                .ThenInclude(lo => lo.LayoutRows)
            .AsSplitQuery()
            .Where(y => !y.Layout.TabId.HasValue)
            .OrderBy(y => y.DefaultId)
            .AsNoTracking();

        var result = planId > 0
            ? await query.FirstOrDefaultAsync(e => e.PlanId == planId, cancellationToken: token)
            : await query.FirstOrDefaultAsync(cancellationToken: token);

        if (result is null)
            return null;

        var layout = result.Layout;
        foreach (var row in layout.LayoutRows)
        {
            if (layoutTypes.TryGetValue(row.LayoutTypeId, out var lt))
                row.LayoutType = lt;
        }

        return result;
    }

    /// <summary>
    /// Get a Layout by tab ID asynchronously
    /// </summary>
    /// <param name="context"><see cref="ITuxDbContext"/></param>
    /// <param name="tabId">Dashboard Tab ID</param>
    /// <param name="token"><see cref="CancellationToken"/> (optional)</param>
    /// <returns><see cref="Layout"/></returns>
    public static Task<Layout?> GetLayoutForTabAsync(this ITuxDbContext context, Guid tabId, CancellationToken token = default) =>
        context.Layouts
            .Include(e => e.LayoutRows)
                .ThenInclude(e => e.LayoutType)
            .Include(e => e.LayoutRows)
                .ThenInclude(e => e.WidgetPlacements)
            .AsNoTracking()
            .FirstOrDefaultAsync(r => r.TabId == tabId, cancellationToken: token);

    /// <summary>
    /// Get the Widget Placements by a LayoutRow ID asynchronously.
    /// </summary>
    /// <param name="context"><see cref="ITuxDbContext"/></param>
    /// <param name="layoutRowId">Layout Row ID</param>
    /// <param name="token"><see cref="CancellationToken"/> (optional)</param>
    /// <returns><see cref="List{WidgetPlacement}"/></returns>
    public static async Task<List<WidgetPlacement>> GetPlacementsByLayoutRowAsync(this ITuxDbContext context,
        Guid layoutRowId, CancellationToken token = default)
    {
        var placements = await context.WidgetPlacements
            .Include(e => e.WidgetSettings)
            .Include(e => e.Widget)
                .ThenInclude(w => w.WidgetDefaults)
            .AsSplitQuery()
            .AsNoTracking()
            .Where(r => r.LayoutRowId == layoutRowId)
            .ToListAsync(cancellationToken: token);

        return await UpdateMissingSettingsAsync(context, placements, token);
    }

    /// <summary>
    /// Get the Widget Placements for several LayoutRows in one query asynchronously (DATA-003: avoids a query per row).
    /// Missing settings are created and saved once for the whole set.
    /// </summary>
    /// <param name="context"><see cref="ITuxDbContext"/></param>
    /// <param name="layoutRowIds">Layout Row IDs</param>
    /// <param name="token"><see cref="CancellationToken"/> (optional)</param>
    /// <returns><see cref="List{WidgetPlacement}"/></returns>
    public static async Task<List<WidgetPlacement>> GetPlacementsByLayoutRowsAsync(this ITuxDbContext context,
        IReadOnlyCollection<Guid> layoutRowIds, CancellationToken token = default)
    {
        if (layoutRowIds.Count == 0)
            return new List<WidgetPlacement>();

        var placements = await context.WidgetPlacements
            .Include(e => e.WidgetSettings)
            .Include(e => e.Widget)
                .ThenInclude(w => w.WidgetDefaults)
            .AsSplitQuery()
            .AsNoTracking()
            .Where(r => layoutRowIds.Contains(r.LayoutRowId))
            .ToListAsync(cancellationToken: token);

        return await UpdateMissingSettingsAsync(context, placements, token);
    }

    /// <summary>
    /// Return a Layout by ID asynchronously
    /// </summary>
    /// <param name="context"><see cref="ITuxDbContext"/></param>
    /// <param name="layoutId">Layout ID</param>
    /// <param name="token"><see cref="CancellationToken"/> (optional)</param>
    /// <returns><see cref="Layout"/></returns>
    public static async Task<Layout?> GetLayoutAsync(this ITuxDbContext context, Guid layoutId, CancellationToken token = default)
    {
        var layout = await context.Layouts
                .Include(lo => lo.LayoutRows)
                    .ThenInclude(row => row.WidgetPlacements)
                        .ThenInclude(wp => wp.Widget)
                            .ThenInclude(w => w.WidgetDefaults)
                .AsNoTracking()
                .FirstOrDefaultAsync(e => e.LayoutId == layoutId, cancellationToken: token);

        if (layout is null)
            return null;

        var layoutTypes = (await context.LayoutTypes.AsNoTracking().ToListAsync(cancellationToken: token))
            .ToDictionary(e => e.LayoutTypeId);
        foreach (var row in layout.LayoutRows)
        {
            if (layoutTypes.TryGetValue(row.LayoutTypeId, out var lt))
                row.LayoutType = lt;
        }

        return layout;
    }

    /// <summary>
    /// Get all widget placements for a dashboard tab asynchronously
    /// </summary>
    /// <param name="context"><see cref="ITuxDbContext"/></param>
    /// <param name="tab"><see cref="DashboardTab"/></param>
    /// <param name="token"><see cref="CancellationToken"/> (optional)</param>
    /// <returns><see cref="List{WidgetPlacement}"/></returns>
    public static Task<List<WidgetPlacement>> GetWidgetsForTabAsync(this ITuxDbContext context, DashboardTab tab, CancellationToken token = default) =>
        GetWidgetsForTabAsync(context, tab.TabId, token);

    /// <summary>
    /// Get all widget placements by a dashboard tab ID asynchronously
    /// </summary>
    /// <param name="context"><see cref="ITuxDbContext"/></param>
    /// <param name="tabId">Dashboard Tab ID</param>
    /// <param name="token"><see cref="CancellationToken"/> (optional)</param>
    /// <returns><see cref="List{WidgetPlacement}"/></returns>
    public static async Task<List<WidgetPlacement>> GetWidgetsForTabAsync(this ITuxDbContext context, Guid tabId, CancellationToken token = default)
    {
        var placements = await context.WidgetPlacements
            .Include(e => e.WidgetSettings)
            .Include(e => e.Widget)
                .ThenInclude(w => w.WidgetDefaults)
            .AsSplitQuery()
            .AsNoTracking().Where(r => r.LayoutRow.Layout.TabId == tabId)
            .ToListAsync(cancellationToken: token);

        return await context.UpdateMissingSettingsAsync(placements, token: token);
    }

    /// <summary>
    /// Get a Widget Placement by ID asynchronously.
    /// </summary>
    /// <param name="context"><see cref="ITuxDbContext"/></param>
    /// <param name="widgetPlacementId">Widget Placement ID</param>
    /// <param name="token"><see cref="CancellationToken"/> (optional)</param>
    /// <returns><see cref="WidgetPlacement"/></returns>
    public static Task<WidgetPlacement?> GetWidgetPlacementAsync(this ITuxDbContext context,
        Guid widgetPlacementId, CancellationToken token = default) =>

        context.WidgetPlacements
            .Include(e => e.WidgetSettings)
            .Include(e => e.Widget)
            .ThenInclude(w => w.WidgetDefaults)
            .AsSplitQuery()
            .FirstOrDefaultAsync(r => r.WidgetPlacementId == widgetPlacementId, cancellationToken: token);

    /// <summary>
    /// Asynchronous version of <see cref="UpdateMissingSettings"/>: saves the missing settings, and on a
    /// duplicate-key conflict with a concurrent load re-reads the stored settings and tries again.
    /// </summary>
    private static async Task<List<WidgetPlacement>> UpdateMissingSettingsAsync(this ITuxDbContext context,
        List<WidgetPlacement> placements, CancellationToken token = default)
    {
        for (var attempt = 1; ; attempt++)
        {
            var added = AddMissingSettings(context, placements);
            if (added.Count == 0) return placements;

            try
            {
                await context.SaveChangesAsync(token);
                return placements;
            }
            catch (DbUpdateException) when (attempt < MissingSettingsSaveAttempts)
            {
                DiscardAddedSettings(context, added);
                var placementIds = added.Select(a => a.WidgetPlacementId).Distinct().ToList();
                var stored = await context.WidgetSettings
                    .AsNoTracking()
                    .Where(s => placementIds.Contains(s.WidgetPlacementId))
                    .ToListAsync(token);
                ReplaceSettings(placements, placementIds, stored);
            }
        }
    }

    #endregion
}