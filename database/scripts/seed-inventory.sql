-- Orbitcart seed data: InventoryDb
-- Idempotent. Product ids match seed-catalog.sql. The smart watch has only 2 units, to demo "insufficient stock".
SET NOCOUNT ON;
SET XACT_ABORT ON;
BEGIN TRANSACTION;

INSERT INTO dbo.StockItems (ProductId, OnHand, Reserved, UpdatedAtUtc)
SELECT v.ProductId, v.OnHand, 0, SYSUTCDATETIME()
FROM (VALUES
    ('22222222-0000-0000-0000-000000000001', 120),
    ('22222222-0000-0000-0000-000000000002',  80),
    ('22222222-0000-0000-0000-000000000003',  40),
    ('22222222-0000-0000-0000-000000000004', 200),
    ('22222222-0000-0000-0000-000000000005',   2),
    ('22222222-0000-0000-0000-000000000006', 150),
    ('22222222-0000-0000-0000-000000000007',  60),
    ('22222222-0000-0000-0000-000000000008', 300)
) AS v (ProductId, OnHand)
WHERE NOT EXISTS (SELECT 1 FROM dbo.StockItems s WHERE s.ProductId = v.ProductId);

COMMIT TRANSACTION;

SELECT ProductId, OnHand, Reserved, OnHand - Reserved AS Available FROM dbo.StockItems ORDER BY ProductId;
