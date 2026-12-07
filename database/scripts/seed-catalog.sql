-- Orbitcart seed data: CatalogDb
-- Idempotent: inserts only rows that do not exist yet. Product ids are shared with seed-pricing.sql and seed-inventory.sql.
SET NOCOUNT ON;
SET XACT_ABORT ON;
BEGIN TRANSACTION;

INSERT INTO dbo.Categories (Id, Name, Slug, Description)
SELECT v.Id, v.Name, v.Slug, v.Description
FROM (VALUES
    ('11111111-0000-0000-0000-000000000001', N'Kitchen',     'kitchen',     N'Appliances and cookware'),
    ('11111111-0000-0000-0000-000000000002', N'Electronics', 'electronics', N'Audio, wearables and accessories'),
    ('11111111-0000-0000-0000-000000000003', N'Outdoors',    'outdoors',    N'Gear for trails and travel')
) AS v (Id, Name, Slug, Description)
WHERE NOT EXISTS (SELECT 1 FROM dbo.Categories c WHERE c.Id = v.Id OR c.Slug = v.Slug);

INSERT INTO dbo.Products (Id, Sku, Name, Description, CategoryId, Brand, ImageUrl, IsActive, CreatedAtUtc, UpdatedAtUtc)
SELECT v.Id, v.Sku, v.Name, v.Description, v.CategoryId, v.Brand, NULL, 1, SYSUTCDATETIME(), SYSUTCDATETIME()
FROM (VALUES
    ('22222222-0000-0000-0000-000000000001', 'KIT-KETTLE-17',  N'Electric Kettle 1.7L',       N'Rapid boil, auto shut-off, stainless steel.', '11111111-0000-0000-0000-000000000001', N'Orbit Home'),
    ('22222222-0000-0000-0000-000000000002', 'KIT-TOASTER-4',  N'Pop-up Toaster 4-Slice',     N'Wide slots, 7 browning levels.',              '11111111-0000-0000-0000-000000000001', N'Orbit Home'),
    ('22222222-0000-0000-0000-000000000003', 'KIT-SKILLET-28', N'Cast Iron Skillet 28cm',     N'Pre-seasoned, oven safe.',                    '11111111-0000-0000-0000-000000000001', N'Forge & Co'),
    ('22222222-0000-0000-0000-000000000004', 'ELE-EARBUDS-01', N'Wireless Earbuds',           N'Noise cancelling, 30h battery with case.',    '11111111-0000-0000-0000-000000000002', N'Soundwave'),
    ('22222222-0000-0000-0000-000000000005', 'ELE-WATCH-03',   N'Smart Watch Series 3',       N'Heart rate, GPS, 5 ATM water resistance.',    '11111111-0000-0000-0000-000000000002', N'Pulse'),
    ('22222222-0000-0000-0000-000000000006', 'ELE-CHARGER-65', N'USB-C Fast Charger 65W',     N'GaN, charges a laptop and phone together.',   '11111111-0000-0000-0000-000000000002', N'Voltix'),
    ('22222222-0000-0000-0000-000000000007', 'OUT-TRAIL-SHOE', N'Trail Running Shoes',        N'Grippy outsole, waterproof upper.',           '11111111-0000-0000-0000-000000000003', N'Ridgeline'),
    ('22222222-0000-0000-0000-000000000008', 'OUT-BOTTLE-1L',  N'Insulated Water Bottle 1L',  N'Keeps drinks cold for 24 hours.',             '11111111-0000-0000-0000-000000000003', N'Ridgeline')
) AS v (Id, Sku, Name, Description, CategoryId, Brand)
WHERE NOT EXISTS (SELECT 1 FROM dbo.Products p WHERE p.Id = v.Id OR p.Sku = v.Sku);

COMMIT TRANSACTION;

SELECT (SELECT COUNT(*) FROM dbo.Categories) AS Categories, (SELECT COUNT(*) FROM dbo.Products) AS Products;
