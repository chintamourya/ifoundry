/* =====================================================================
   RateAnalyser - sample configuration taken from the UI screens
   Motor (TPL, Comprehensive) with the Car Details and User Details masters,
   Home (Silver, Gold) with no masters or factors yet.
   Runs only when dbo.Product is empty.
   ===================================================================== */
SET NOCOUNT ON;

IF EXISTS (SELECT 1 FROM dbo.Product)
BEGIN
    PRINT 'dbo.Product already has data - seed skipped.';
    RETURN;
END

BEGIN TRAN;

INSERT dbo.Product (Code, Name, SortOrder) VALUES (N'Motor', N'Motor', 1), (N'Home', N'Home', 2);

DECLARE @Motor INT = (SELECT ProductId FROM dbo.Product WHERE Code = N'Motor');
DECLARE @Home  INT = (SELECT ProductId FROM dbo.Product WHERE Code = N'Home');

INSERT dbo.ProductPlan (ProductId, Code, Name, Description, SortOrder) VALUES
 (@Motor, N'TPL',           N'TPL',           N'Motor plan', 1),
 (@Motor, N'Comprehensive', N'Comprehensive', N'Motor plan', 2),
 (@Home,  N'Silver',        N'Silver',        N'Home plan',  1),
 (@Home,  N'Gold',          N'Gold',          N'Home plan',  2);

-- ---- Motor master tables ----
INSERT dbo.MasterTable (ProductId, Code, Name, SortOrder) VALUES
 (@Motor, N'CarDetails',  N'Car Details Master',  1),
 (@Motor, N'UserDetails', N'User Details Master', 2);

DECLARE @Car  INT = (SELECT MasterTableId FROM dbo.MasterTable WHERE ProductId = @Motor AND Code = N'CarDetails');
DECLARE @User INT = (SELECT MasterTableId FROM dbo.MasterTable WHERE ProductId = @Motor AND Code = N'UserDetails');

INSERT dbo.MasterColumn (MasterTableId, Code, Label, SortOrder, IsRequired, IsKey, MaxLength) VALUES
 (@Car,  N'BodyName',     N'Body Name',     1, 1, 0, 100),
 (@Car,  N'BodyCode',     N'Body Code',     2, 1, 1, 20),
 (@Car,  N'MakeName',     N'Make Name',     3, 1, 0, 100),
 (@Car,  N'MakeCode',     N'Make Code',     4, 1, 1, 20),
 (@Car,  N'ModelName',    N'Model Name',    5, 1, 0, 100),
 (@Car,  N'ModelCode',    N'Model Code',    6, 1, 1, 20),
 (@User, N'PostalCity',   N'Postal City',   1, 1, 0, 100),
 (@User, N'PostalCode',   N'Postal Code',   2, 1, 1, 20),
 (@User, N'PostalRegion', N'Postal Region', 3, 1, 0, 100);

INSERT dbo.MasterRow (MasterTableId, RowJson, CreatedUtc, CreatedBy) VALUES
 (@Car,  N'{"BodyName":"Sedan","BodyCode":"SED","MakeName":"Toyota","MakeCode":"TOY","ModelName":"Camry","ModelCode":"CAM"}',     SYSUTCDATETIME(), N'seed'),
 (@Car,  N'{"BodyName":"SUV","BodyCode":"SUV","MakeName":"Hyundai","MakeCode":"HYU","ModelName":"Tucson","ModelCode":"TUC"}',      SYSUTCDATETIME(), N'seed'),
 (@Car,  N'{"BodyName":"Hatchback","BodyCode":"HAT","MakeName":"Kia","MakeCode":"KIA","ModelName":"Rio","ModelCode":"RIO"}',       SYSUTCDATETIME(), N'seed'),
 (@User, N'{"PostalCity":"Riyadh","PostalCode":"11564","PostalRegion":"Central"}', SYSUTCDATETIME(), N'seed'),
 (@User, N'{"PostalCity":"Jeddah","PostalCode":"21589","PostalRegion":"Western"}', SYSUTCDATETIME(), N'seed'),
 (@User, N'{"PostalCity":"Dammam","PostalCode":"32241","PostalRegion":"Eastern"}', SYSUTCDATETIME(), N'seed');

-- Both Motor plans show both masters.
INSERT dbo.PlanMasterTable (PlanId, MasterTableId, SortOrder)
SELECT pl.PlanId, mt.MasterTableId, mt.SortOrder
FROM dbo.ProductPlan pl CROSS JOIN dbo.MasterTable mt
WHERE pl.ProductId = @Motor AND mt.ProductId = @Motor;

-- ---- Factors for both Motor plans (same six dropdowns as the UI) ----
INSERT dbo.Factor (PlanId, Code, Label, XmlElement, MasterTableId, MasterColumnCode, SortOrder, IsRequired)
SELECT pl.PlanId, v.Code, v.Label, v.Code, CASE WHEN v.Tbl = N'CarDetails' THEN @Car ELSE @User END, v.Code, v.Sort, 1
FROM dbo.ProductPlan pl
CROSS JOIN (VALUES
    (N'BodyName',     N'Body Name',     N'CarDetails',  1),
    (N'MakeName',     N'Make Name',     N'CarDetails',  2),
    (N'ModelName',    N'Model Name',    N'CarDetails',  3),
    (N'PostalCity',   N'Postal City',   N'UserDetails', 4),
    (N'PostalCode',   N'Postal Code',   N'UserDetails', 5),
    (N'PostalRegion', N'Postal Region', N'UserDetails', 6)
) AS v(Code, Label, Tbl, Sort)
WHERE pl.ProductId = @Motor;

-- ---- Result mapping (placeholders that match the built-in mock response) ----
-- Replace the XPaths with the real iFoundry GetRate response paths.
INSERT dbo.PlanResultField (PlanId, Label, XPath, SortOrder)
SELECT pl.PlanId, v.Label, v.XPath, v.Sort
FROM dbo.ProductPlan pl
CROSS JOIN (VALUES
    (N'Base premium', N'//BasePremium', 1),
    (N'VAT',          N'//Vat',         2)
) AS v(Label, XPath, Sort)
WHERE pl.ProductId = @Motor;

COMMIT;
PRINT 'Seed complete.';
