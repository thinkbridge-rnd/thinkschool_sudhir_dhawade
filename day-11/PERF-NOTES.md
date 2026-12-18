# Day 11 Task 1: Profile a slow endpoint

## Setup
- Endpoint: GET /perf/authors-slow (Development only)
- Data: 20,000 quotes, 50 authors (400 each), seeded with day-11/sql/00-seed-perf.sql
- Run: plain `dotnet run` (dev SQL logging on), local Docker SQL Server, same laptop as the load tool

## Baseline (bombardier)
Command: bombardier -c 5 -d 60s -t 60s -l http://localhost:5290/perf/authors-slow
- p50: 1.39 s
- p99: 2.08 s
- Requests: 214, all 2xx, no timeouts
- Earlier run of the same command: p50 1.48 s, p99 2.76 s (run-to-run variation)

## SQL emitted
Per author (repeated for each of the 50 authors):
    SELECT [q].[Id], [q].[Author], [q].[CreatedAt], [q].[IsDeleted], [q].[OwnerId], [q].[Text]
    FROM [Quotes] AS [q]
    WHERE [q].[IsDeleted] = CAST(0 AS bit) AND [q].[Author] = @author

Once per request:
    SELECT DISTINCT [q].[Author] FROM [Quotes] AS [q] WHERE [q].[IsDeleted] = CAST(0 AS bit)

## Execution plans
- before-plan-author-scan.png: Clustered Index Scan on PK_Quotes -> Filter -> SELECT.
  20K rows read, 400 returned. Logical reads: 344.
- before-plan-distinct.png: Clustered Index Scan -> Hash Match (Aggregate) -> SELECT.
  20K rows read, 50 returned. Logical reads: 344.

## The two biggest problems
1. N+1: the code runs one query to get the author list, then more query per author. So it becomes 1+50 = 51 query for per request.

2. Missing index: Author is nvarchar(max), which can't be an index key, So every per-author query scans all 20k rows to return 400 quotes.


