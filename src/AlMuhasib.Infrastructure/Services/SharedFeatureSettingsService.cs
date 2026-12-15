using System.Text.Json;
using System.Text.Json.Serialization;
using AlMuhasib.Core.Entities;
using AlMuhasib.Core.Interfaces;
using AlMuhasib.Core.Interfaces.Services;
using AlMuhasib.Core.Models.Ux;
using AlMuhasib.Infrastructure.Data;
using AlMuhasib.Sync;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace AlMuhasib.Infrastructure.Services;

/// <summary>
/// مصدر مركزي لإعدادات الميزات — Singleton مع Cache + RowVersion concurrency + Revision polling.
/// </summary>
public sealed class SharedFeatureSettingsService : ISharedFeatureSettingsService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private readonly IDbContextFactory<AppDbContext> _contextFactory;
    private readonly ICurrentUserService _currentUser;
    private readonly ILogger<SharedFeatureSettingsService> _logger;
    private readonly object _gate = new();

    private SharedFeatureSettingsPayload _cache = new();
    private long _revision;
    private bool _ready;
    private byte[]? _rowVersion;

    public SharedFeatureSettingsService(
        IDbContextFactory<AppDbContext> contextFactory,
        ICurrentUserService currentUser,
        ILogger<SharedFeatureSettingsService> logger)
    {
        _contextFactory = contextFactory;
        _currentUser = currentUser;
        _logger = logger;
    }

    public bool IsReady
    {
        get { lock (_gate) return _ready; }
    }

    public long CurrentRevision
    {
        get { lock (_gate) return _revision; }
    }

    public SharedFeatureSettingsPayload Current
    {
        get { lock (_gate) return _cache.Clone(); }
    }

    public BusinessFeatureFlags Flags => Current.Flags;

    public event EventHandler? Changed;

    public async Task EnsureLoadedAsync(
        SharedFeatureSettingsPayload? seedFromLocal = null,
        CancellationToken cancellationToken = default)
    {
        await using var context = await _contextFactory.CreateDbContextAsync(cancellationToken);
        context.BypassBranchFilter = true;

        var row = await context.SharedFeatureSettings
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == SharedFeatureSettings.SingletonId, cancellationToken);

        if (row is null)
        {
            var seed = seedFromLocal ?? new SharedFeatureSettingsPayload();
            var entity = new SharedFeatureSettings
            {
                Id = SharedFeatureSettings.SingletonId,
                SyncId = ProductPricingSyncIds.SharedFeatureSettings,
                SettingsJson = Serialize(seed),
                Revision = 1,
                LastModifiedMachine = Environment.MachineName,
                CreatedAt = DateTime.UtcNow,
                CreatedBy = string.IsNullOrWhiteSpace(_currentUser.Username) ? "System" : _currentUser.Username
            };

            context.SharedFeatureSettings.Add(entity);
            try
            {
                await context.SaveChangesAsync(cancellationToken);
                row = entity;
                _logger.LogInformation("Seeded SharedFeatureSettings from local preferences (Revision=1).");
            }
            catch (DbUpdateException)
            {
                // حاسبة أخرى أنشأت الصف في نفس اللحظة.
                row = await context.SharedFeatureSettings
                    .AsNoTracking()
                    .FirstAsync(x => x.Id == SharedFeatureSettings.SingletonId, cancellationToken);
            }
        }

        ApplyCache(Deserialize(row.SettingsJson), row.Revision, row.RowVersion);
    }

    public async Task<SharedFeatureSaveResult> SaveAsync(
        SharedFeatureSettingsPayload payload,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(payload);
        payload = payload.Clone();
        payload.Version = SharedFeatureSettingsPayload.CurrentVersion;

        const int maxAttempts = 3;
        for (var attempt = 1; attempt <= maxAttempts; attempt++)
        {
            try
            {
                await using var context = await _contextFactory.CreateDbContextAsync(cancellationToken);
                context.BypassBranchFilter = true;

                var row = await context.SharedFeatureSettings
                    .FirstOrDefaultAsync(x => x.Id == SharedFeatureSettings.SingletonId, cancellationToken);

                if (row is null)
                {
                    row = new SharedFeatureSettings
                    {
                        Id = SharedFeatureSettings.SingletonId,
                        SyncId = ProductPricingSyncIds.SharedFeatureSettings,
                        CreatedAt = DateTime.UtcNow,
                        CreatedBy = _currentUser.Username ?? Environment.MachineName,
                        Revision = 0
                    };
                    context.SharedFeatureSettings.Add(row);
                }
                else if (_rowVersion is { Length: > 0 })
                {
                    // Optimistic concurrency against the cached RowVersion.
                    context.Entry(row).Property(x => x.RowVersion).OriginalValue = _rowVersion;
                }

                row.SettingsJson = Serialize(payload);
                row.Revision += 1;
                row.LastModifiedMachine = Environment.MachineName;
                row.UpdatedAt = DateTime.UtcNow;
                row.UpdatedBy = _currentUser.Username ?? Environment.MachineName;
                row.IsDeleted = false;
                row.DeletedAt = null;
                row.DeletedBy = null;

                await context.SaveChangesAsync(cancellationToken);

                // Reload RowVersion after save.
                var saved = await context.SharedFeatureSettings.AsNoTracking()
                    .FirstAsync(x => x.Id == SharedFeatureSettings.SingletonId, cancellationToken);

                ApplyCache(payload, saved.Revision, saved.RowVersion);
                RaiseChanged();
                return SharedFeatureSaveResult.Ok(saved.Revision);
            }
            catch (DbUpdateConcurrencyException ex)
            {
                _logger.LogWarning(ex, "SharedFeatureSettings concurrency conflict (attempt {Attempt}).", attempt);
                await TryRefreshAsync(cancellationToken);
                if (attempt == maxAttempts)
                {
                    return SharedFeatureSaveResult.Conflict(
                        CurrentRevision,
                        "تم تعديل الإعدادات من حاسبة أخرى في نفس الوقت. أُعيد تحميل أحدث نسخة — احفظ مرة أخرى إن لزم.");
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to save SharedFeatureSettings.");
                return SharedFeatureSaveResult.Fail(ex.Message);
            }
        }

        return SharedFeatureSaveResult.Fail("تعذر حفظ إعدادات الميزات.");
    }

    public async Task<bool> TryRefreshAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            await using var context = await _contextFactory.CreateDbContextAsync(cancellationToken);
            context.BypassBranchFilter = true;

            var row = await context.SharedFeatureSettings.AsNoTracking()
                .FirstOrDefaultAsync(x => x.Id == SharedFeatureSettings.SingletonId, cancellationToken);

            if (row is null)
                return false;

            long known;
            lock (_gate) known = _revision;
            if (row.Revision == known && _ready)
                return false;

            ApplyCache(Deserialize(row.SettingsJson), row.Revision, row.RowVersion);
            RaiseChanged();
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "SharedFeatureSettings refresh skipped.");
            return false;
        }
    }

    private void ApplyCache(SharedFeatureSettingsPayload payload, long revision, byte[]? rowVersion)
    {
        lock (_gate)
        {
            _cache = payload.Clone();
            _revision = revision;
            _rowVersion = rowVersion is null ? null : (byte[])rowVersion.Clone();
            _ready = true;
        }
    }

    private void RaiseChanged()
    {
        try { Changed?.Invoke(this, EventArgs.Empty); }
        catch { /* ignore subscriber errors */ }
    }

    private static string Serialize(SharedFeatureSettingsPayload payload) =>
        JsonSerializer.Serialize(payload, JsonOptions);

    private static SharedFeatureSettingsPayload Deserialize(string? json)
    {
        if (string.IsNullOrWhiteSpace(json) || json == "{}")
            return new SharedFeatureSettingsPayload();

        try
        {
            return JsonSerializer.Deserialize<SharedFeatureSettingsPayload>(json, JsonOptions)
                   ?? new SharedFeatureSettingsPayload();
        }
        catch
        {
            return new SharedFeatureSettingsPayload();
        }
    }
}
