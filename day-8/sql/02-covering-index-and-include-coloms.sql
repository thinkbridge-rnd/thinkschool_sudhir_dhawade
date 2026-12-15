
set statistics io on;

CREATE NONCLUSTERED INDEX IX_Orders_CustomerName ON Orders (CustomerName);
SELECT Id, CustomerName, OrderDate, Status FROM dbo.Orders WHERE CustomerName = 'Customer 42';

-- BEFORE INCLUDING : Table 'Orders'. Scan count 1, logical reads 318, physical reads 0, page server reads 0, read-ahead reads 0, page server read-ahead reads 0, lob logical reads 0, lob physical reads 0, lob page server reads 0, lob read-ahead reads 0, lob page server read-ahead reads 0.


DROP INDEX IX_Orders_CustomerName ON Orders;
CREATE NONCLUSTERED INDEX IX_Orders_CustomerName
ON dbo.Orders(CustomerName)
INCLUDE (OrderDate, Status);

select Id, CustomerName, OrderDate, Status  from dbo.Orders where CustomerName = 'Customer 42';

-- AFTER INCLUDING: Table 'Orders'. Scan count 1, logical reads 4, physical reads 0, page server reads 0, read-ahead reads 0, page server read-ahead reads 0, lob logical reads 0, lob physical reads 0, lob page server reads 0, lob read-ahead reads 0, lob page server read-ahead reads 0.
--LOGICAL READS DELTA: before 318 -> after 4 which is 314 fewer 