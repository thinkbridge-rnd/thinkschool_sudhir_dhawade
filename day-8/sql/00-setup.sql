
-- Create 100,000 sample orders

DROP TABLE IF EXISTS dbo.Orders;

CREATE TABLE dbo.Orders
(
    Id INT IDENTITY(1,1),
    CustomerName VARCHAR(50),
    OrderDate DATE,
    Amount DECIMAL(10,2),
    Status VARCHAR(20)
);

INSERT INTO dbo.Orders
    (CustomerName, OrderDate, Amount, Status)

SELECT
    CONCAT('Customer ', value % 1000),
    DATEADD(DAY, value % 730, '2024-01-01'),
    100 + (value % 9900),
    CASE
        WHEN value % 20 = 0 THEN 'Pending'
        WHEN value % 20 = 1 THEN 'Cancelled'
        ELSE 'Delivered'
    END
FROM GENERATE_SERIES(1, 100000);


