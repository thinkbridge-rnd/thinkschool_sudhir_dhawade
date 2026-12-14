
SELECT
    Author,
    Text,
    CreatedAt,
    COUNT(*) OVER (PARTITION BY Author
                   ORDER BY CreatedAt, Id
                   ROWS BETWEEN UNBOUNDED PRECEDING AND CURRENT ROW) AS RunningCount,
    DATEDIFF(day,
             LAG(CreatedAt) OVER (PARTITION BY Author ORDER BY CreatedAt, Id),
             CreatedAt) AS GapDays
FROM Quotes
WHERE IsDeleted = 0
ORDER BY Author, CreatedAt, Id;
