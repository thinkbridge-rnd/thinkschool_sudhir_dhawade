-- Total number of requests SQL Server has received since it started.
-- Run once before the load test and once after it.
-- DB queries per second = (after - before) / 30
-- command : bombardier -c 50 -d 30s -l "http://localhost:5290/api/quotes?page=1&size=10"

-- command for running the application with specific Serilog logging overrides: 
-- dotnet run -- --Serilog:MinimumLevel:Override:Microsoft.EntityFrameworkCore.Database.Command=Warning --Serilog:MinimumLevel:Override:Serilog.AspNetCore=Warning


SELECT cntr_value
FROM sys.dm_os_performance_counters
WHERE counter_name = 'Batch Requests/sec';

-- BEFORE the cache (bombardier -c 50 -d 30s)
-- before: 35623
-- after:  293160
-- (293160 - 35623) / 30 = 8861 queries per second, p99 = 22.76 ms

-- AFTER adding the cache
-- before: 295837
-- after: 295896
-- (295896 - 295837) / 30 = 1.97 queries per second, p99 = 3.42ms



-- Stampede protection : database was read once (2 queries), not 100 times (200 queries). All 100 requests took almost the same time, about 335 ms, because 99 of them waited for the first one and shared its answer.
-- bombardier -c 100 -n 100 "http://localhost:5290/api/quotes?page=1&size=10"
-- Bombarding http://localhost:5290/api/quotes?page=1&size=10 with 100 request(s) using 100 connection(s)
--  100 / 100 [=========================================================================================================================================================] 100.00% 246/s 0s
-- Done!
-- Statistics        Avg      Stdev        Max
--   Reqs/sec       447.95    1795.30    7615.16
--   Latency      334.56ms   563.79us   335.74ms
--   HTTP codes:
--     1xx - 0, 2xx - 100, 3xx - 0, 4xx - 0, 5xx - 0
--     others - 0
--   Throughput:   527.40KB/s

