USE EfCoreLab;
GO
DROP TABLE IF EXISTS dbo.Quotes;
CREATE TABLE dbo.Quotes (
    Id        int            IDENTITY(1,1) NOT NULL PRIMARY KEY,
    Author    nvarchar(max)  NOT NULL,
    [Text]    nvarchar(max)  NOT NULL,
    CreatedAt datetimeoffset NOT NULL,
    IsDeleted bit            NOT NULL,
    OwnerId   nvarchar(max)  NOT NULL
);
GO
INSERT INTO dbo.Quotes (Author, [Text], CreatedAt, IsDeleted, OwnerId)
SELECT CONCAT('Author ', value % 100),
       CONCAT('Quote text number ', value),
       SYSDATETIMEOFFSET(),
       0,
       'owner-1'
FROM GENERATE_SERIES(1, 10000);
GO
SELECT *  FROM dbo.Quotes;