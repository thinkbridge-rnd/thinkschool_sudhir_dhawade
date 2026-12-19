```

BenchmarkDotNet v0.15.8, Linux Ubuntu 24.04.5 LTS (Noble Numbat)
11th Gen Intel Core i5-1145G7 2.60GHz (Max: 0.40GHz), 1 CPU, 8 logical and 4 physical cores
.NET SDK 10.0.405
  [Host]     : .NET 10.0.16 (10.0.16, 10.0.1626.57010), X64 RyuJIT x86-64-v4
  DefaultJob : .NET 10.0.16 (10.0.16, 10.0.1626.57010), X64 RyuJIT x86-64-v4


```
| Method | Mean     | Error     | StdDev    | Ratio | RatioSD | Gen0    | Allocated | Alloc Ratio |
|------- |---------:|----------:|----------:|------:|--------:|--------:|----------:|------------:|
| Ef     | 2.766 ms | 0.0773 ms | 0.2216 ms |  1.01 |    0.11 | 31.2500 | 153.21 KB |        1.00 |
| Dapper | 2.284 ms | 0.0454 ms | 0.1096 ms |  0.83 |    0.07 | 23.4375 |  95.36 KB |        0.62 |
