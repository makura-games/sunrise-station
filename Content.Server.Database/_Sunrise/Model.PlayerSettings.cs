using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace Content.Server.Database;

public abstract partial class ServerDbContext
{
    public DbSet<SunrisePlayerSettingsSnapshot> SunrisePlayerSettingsSnapshots { get; set; } = default!;
    public DbSet<SunrisePlayerSetting> SunrisePlayerSettings { get; set; } = default!;
}

/// <summary>
/// Последний снимок игрока. Связей с прежними таблицами нет: откат приложения не меняет их поведение.
/// </summary>
[Table("sunrise_player_settings_snapshot"), Index(nameof(LastSeenUtc))]
public sealed class SunrisePlayerSettingsSnapshot
{
    [Key, Column("user_id")]
    public Guid UserId { get; set; }

    [Column("last_seen_utc")]
    public DateTime LastSeenUtc { get; set; }

    public List<SunrisePlayerSetting> Values { get; set; } = new();
}

/// <summary>
/// Нормализованное значение настройки; один игрок учитывается один раз на каждую настройку.
/// </summary>
[Table("sunrise_player_setting"), PrimaryKey(nameof(UserId), nameof(Setting)), Index(nameof(Setting), nameof(Value))]
public sealed class SunrisePlayerSetting
{
    [Column("user_id")]
    public Guid UserId { get; set; }

    [Required, MaxLength(160), Column("setting")]
    public string Setting { get; set; } = string.Empty;

    [Required, MaxLength(128), Column("value")]
    public string Value { get; set; } = string.Empty;

    [ForeignKey(nameof(UserId))]
    public SunrisePlayerSettingsSnapshot Snapshot { get; set; } = default!;
}
