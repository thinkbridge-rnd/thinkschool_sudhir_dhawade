-- SELECT name, type_desc FROM sys.indexes WHERE object_id = OBJECT_ID('dbo.Orders');
USE Day8Indexes;
SET STATISTICS IO ON;


-- 1. Clustered index on Id

-- BEFORE (heap)
SELECT * FROM Orders WHERE Id = 50000;

--Before: Scan count 1, logical reads 641, physical reads 0, page server reads 0, read-ahead reads 0, page server read-ahead reads 0, lob logical reads 0, lob physical reads 0, lob page server reads 0, lob read-ahead reads 0, lob page server read-ahead reads 0.

CREATE CLUSTERED INDEX CIX_Orders_Id ON Orders (Id);
SELECT * FROM Orders WHERE Id = 50000;
--AFTER: Table 'Orders'. Scan count 1, logical reads 3, physical reads 0, page server reads 0, read-ahead reads 0, page server read-ahead reads 0, lob logical reads 0, lob physical reads 0, lob page server reads 0, lob read-ahead reads 0, lob page server read-ahead reads 0.



-- 2. Non-clustered index on CustomerName
SELECT Id, CustomerName FROM dbo.Orders WHERE CustomerName = 'Customer 42';
--BEFORE: Table 'Orders'. Scan count 1, logical reads 676, physical reads 0, page server reads 0, read-ahead reads 0, page server read-ahead reads 0, lob logical reads 0, lob physical reads 0, lob page server reads 0, lob read-ahead reads 0, lob page server read-ahead reads 0.

CREATE NONCLUSTERED INDEX IX_Orders_CustomerName ON Orders (CustomerName);
SELECT Id, CustomerName FROM dbo.Orders WHERE CustomerName = 'Customer 42';
--AFTER: Table 'Orders'. Scan count 1, logical reads 3, physical reads 0, page server reads 0, read-ahead reads 0, page server read-ahead reads 0, lob logical reads 0, lob physical reads 0, lob page server reads 0, lob read-ahead reads 0, lob page server read-ahead reads 0


-- 3. Non-clustered index on OrderDate

SELECT Id, OrderDate FROM dbo.Orders WHERE OrderDate = '2025-03-15';
--BEFORE: Table 'Orders'. Scan count 1, logical reads 676, physical reads 0, page server reads 0, read-ahead reads 0, page server read-ahead reads 0, lob logical reads 0, lob physical reads 0, lob page server reads 0, lob read-ahead reads 0, lob page server read-ahead reads 0.

CREATE NONCLUSTERED INDEX IX_Orders_OrderDate ON Orders (OrderDate);
SELECT ID, OrderDate FROM dbo.Orders WHERE OrderDate = '2025-03-15';
--AFTER: Table 'Orders'. Scan count 1, logical reads 3, physical reads 0, page server reads 0, read-ahead reads 0, page server read-ahead reads 0, lob logical reads 0, lob physical reads 0, lob page server reads 0, lob read-ahead reads 0, lob page server read-ahead reads 0.


--     One line on the write-side cost you

-- Creating clustered and non-clustered indexes improved read performance, 
-- but increased write overhead because SQL Server must maintain all three indexes 
-- whenever rows are inserted, updated, or deleted.