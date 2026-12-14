---
name: sqlite-busy-and-slow-import
description: "Microsoft.Data.Sqlite write path: one transaction + reused command, sync APIs, no Cache=Shared with WAL, explicit single writer, PRAGMA optimize not per pooled close"
tags: [sqlite]
runs: 1
max_turns: 8
allowed_tools: [Read, Glob, Grep, Skill]
---

Our ASP.NET Core 10 API stores sensor readings in SQLite through plain Microsoft.Data.Sqlite (WAL mode is
on). Under load, concurrent POSTs fail with "database is locked", and the nightly import of 50k readings
takes several minutes.

```csharp
public sealed class ReadingStore
{
    private const string Cs = "Data Source=/data/readings.db;Cache=Shared";

    public async Task AddAsync(Reading r, CancellationToken ct)
    {
        await using var conn = new SqliteConnection(Cs);
        await conn.OpenAsync(ct);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "INSERT INTO readings (sensor_id, ts, value) VALUES ($s, $t, $v)";
        cmd.Parameters.AddWithValue("$s", r.SensorId);
        cmd.Parameters.AddWithValue("$t", r.Timestamp);
        cmd.Parameters.AddWithValue("$v", r.Value);
        await cmd.ExecuteNonQueryAsync(ct);

        await using var optimize = conn.CreateCommand();   // SQLite docs: run optimize before closing
        optimize.CommandText = "PRAGMA optimize;";
        await optimize.ExecuteNonQueryAsync(ct);
    }

    public async Task ImportAsync(IReadOnlyList<Reading> rows, CancellationToken ct)
    {
        foreach (var r in rows) await AddAsync(r, ct);
    }
}
```

What should we change? Brief answer.
