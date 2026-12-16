using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Tuxboard.Core.Configuration;
using Tuxboard.Core.Data.Context;

namespace Tuxboard.Core.Tests.Infrastructure.Services;

/// <summary>
/// A test double that wraps TuxDbContext to record SaveChanges call counts and
/// tokens so tests can assert against single-save semantics.
/// </summary>
internal sealed class TestTuxDbContext<T>(DbContextOptions<TuxDbContext<T>> options, IOptions<TuxboardConfig> config)
    : TuxDbContext<T>(options, config)
    where T : struct
{
    public int SaveChangesAsyncCallCount { get; private set; }
    public List<CancellationToken> CapturedAsyncTokens { get; } = new();
    public int SaveChangesCallCount { get; private set; }

    /// <summary>
    /// Runs once, just before the first save of this context. Lets a test write through another
    /// context at that moment to simulate a concurrent request winning a race.
    /// </summary>
    public Action? BeforeFirstSave { get; set; }

    private void RunBeforeFirstSave()
    {
        var action = BeforeFirstSave;
        BeforeFirstSave = null;
        action?.Invoke();
    }

    public override async Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        SaveChangesAsyncCallCount++;
        CapturedAsyncTokens.Add(cancellationToken);
        RunBeforeFirstSave();
        return await base.SaveChangesAsync(cancellationToken);
    }

    public override int SaveChanges()
    {
        SaveChangesCallCount++;
        RunBeforeFirstSave();
        return base.SaveChanges();
    }
}
