using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Claims.Api.Infrastructure;

/// <summary>
/// All timestamps are stored as UTC, but SQLite does not keep DateTime.Kind, so values would come back
/// as "Unspecified" and be serialised without a 'Z' (browsers would then show the wrong local time).
/// This marks every DateTime read from the database as UTC.
/// </summary>
public class UtcDateTimeConverter() : ValueConverter<DateTime, DateTime>(
    v => v.Kind == DateTimeKind.Utc ? v : v.ToUniversalTime(),
    v => DateTime.SpecifyKind(v, DateTimeKind.Utc));
