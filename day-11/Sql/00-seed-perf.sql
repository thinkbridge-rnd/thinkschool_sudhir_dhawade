USE QuotesDb;


INSERT INTO dbo.Quotes (Author, [Text], CreatedAt, IsDeleted, OwnerId)
SELECT CONCAT('Perf Author ', value % 50),
       CONCAT('Perf quote number ', value),
       SYSDATETIMEOFFSET(),
       0,
       'perf-seed'
FROM GENERATE_SERIES(1, 20000);
GO
SELECT COUNT(*) AS PerfRows, COUNT(DISTINCT Author) AS Authors
FROM dbo.Quotes WHERE OwnerId = 'perf-seed';