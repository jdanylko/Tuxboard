using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Tuxboard.Core.Tests.Infrastructure.Services;

/// <summary>
/// Counts the SELECT commands that read the WidgetPlacement table. A split query counts once per command
/// (the placements, then each included collection).
/// </summary>
internal sealed class PlacementQueryCounter : DbCommandInterceptor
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
