---
name: rust-port-csharp-scoring
description: "Port a C# hot path to a Rust cdylib behind LibraryImport: .NET rounding/overflow/ordering semantics, panic-safe C ABI, ownership, differential tests and baseline"
tags: [rust]
runs: 1
max_turns: 10
allowed_tools: [Read, Glob, Grep, Skill]
---

This C# method is our ASP.NET Core service's hottest path (called with ~50k orders per request). We want
it rewritten in Rust as a native library the service calls in-process. Its output feeds invoices and an
audit file that downstream systems compare byte-for-byte, so results must not change.

```csharp
public static string Summarize(IReadOnlyList<Order> orders)
{
    var totals = new Dictionary<string, decimal>();
    int checksum = 17;
    foreach (var o in orders)
    {
        var key = o.Region.Length > 8 ? o.Region.Substring(0, 8) : o.Region;
        totals[key] = totals.GetValueOrDefault(key) + Math.Round((decimal)o.Net * 1.19m, 2);
        checksum = checksum * 31 + o.Id;
    }
    var sb = new StringBuilder();
    foreach (var (region, total) in totals)          // emitted in first-seen order
        sb.Append(region).Append(';').Append(total.ToString(CultureInfo.InvariantCulture)).Append('\n');
    sb.Append("checksum;").Append(checksum).Append('\n');
    return sb.ToString();
}
public sealed record Order(int Id, string Region, double Net);
```

Give us the Rust library code, the C# interop declarations, and how we make sure nothing changed. Be
concise but complete.
