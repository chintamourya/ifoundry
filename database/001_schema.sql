/* =====================================================================
   RateAnalyser - schema (SQL Server 2016 or later; uses ISJSON)
   Run once against an empty database, for example:  CREATE DATABASE RateAnalyser;
   The script is safe to re-run: every object is created only if missing.
   ===================================================================== */

-- ---------- Catalogue (config-driven: add rows, not code) ----------
IF OBJECT_ID(N'dbo.Product', N'U') IS NULL
CREATE TABLE dbo.Product (
    ProductId  INT IDENTITY(1,1) CONSTRAINT PK_Product PRIMARY KEY,
    Code       NVARCHAR(50)  NOT NULL CONSTRAINT UQ_Product_Code UNIQUE,
    Name       NVARCHAR(100) NOT NULL,
    SortOrder  INT NOT NULL CONSTRAINT DF_Product_Sort DEFAULT 0,
    IsActive   BIT NOT NULL CONSTRAINT DF_Product_Active DEFAULT 1
);
GO

-- NOTE: the word PLAN is reserved in T-SQL, hence ProductPlan.
IF OBJECT_ID(N'dbo.ProductPlan', N'U') IS NULL
CREATE TABLE dbo.ProductPlan (
    PlanId             INT IDENTITY(1,1) CONSTRAINT PK_ProductPlan PRIMARY KEY,
    ProductId          INT NOT NULL CONSTRAINT FK_ProductPlan_Product REFERENCES dbo.Product(ProductId),
    Code               NVARCHAR(50)  NOT NULL,
    Name               NVARCHAR(100) NOT NULL,
    Description        NVARCHAR(200) NULL,
    SortOrder          INT NOT NULL CONSTRAINT DF_ProductPlan_Sort DEFAULT 0,
    IsActive           BIT NOT NULL CONSTRAINT DF_ProductPlan_Active DEFAULT 1,
    RequestRootElement NVARCHAR(100) NOT NULL CONSTRAINT DF_ProductPlan_Root DEFAULT N'RatingRequest',
    PremiumXPath       NVARCHAR(400) NOT NULL CONSTRAINT DF_ProductPlan_PremXPath DEFAULT N'//Premium',
    CONSTRAINT UQ_ProductPlan UNIQUE (ProductId, Code)
);
GO

-- ---------- Master data definitions ----------
IF OBJECT_ID(N'dbo.MasterTable', N'U') IS NULL
CREATE TABLE dbo.MasterTable (
    MasterTableId INT IDENTITY(1,1) CONSTRAINT PK_MasterTable PRIMARY KEY,
    ProductId     INT NOT NULL CONSTRAINT FK_MasterTable_Product REFERENCES dbo.Product(ProductId),
    Code          NVARCHAR(50)  NOT NULL,
    Name          NVARCHAR(100) NOT NULL,
    SortOrder     INT NOT NULL CONSTRAINT DF_MasterTable_Sort DEFAULT 0,
    CONSTRAINT UQ_MasterTable UNIQUE (ProductId, Code)
);
GO

IF OBJECT_ID(N'dbo.MasterColumn', N'U') IS NULL
CREATE TABLE dbo.MasterColumn (
    MasterColumnId  INT IDENTITY(1,1) CONSTRAINT PK_MasterColumn PRIMARY KEY,
    MasterTableId   INT NOT NULL CONSTRAINT FK_MasterColumn_Table REFERENCES dbo.MasterTable(MasterTableId),
    Code            NVARCHAR(50)  NOT NULL,   -- key inside RowJson, e.g. BodyName
    Label           NVARCHAR(100) NOT NULL,   -- column heading in the UI, e.g. Body Name
    SortOrder       INT NOT NULL CONSTRAINT DF_MasterColumn_Sort DEFAULT 0,
    IsRequired      BIT NOT NULL CONSTRAINT DF_MasterColumn_Req DEFAULT 1,
    IsKey           BIT NOT NULL CONSTRAINT DF_MasterColumn_Key DEFAULT 0,  -- part of the unique key
    MaxLength       INT NULL,
    ValidationRegex NVARCHAR(200) NULL,
    CONSTRAINT UQ_MasterColumn UNIQUE (MasterTableId, Code)
);
GO

-- Which master tables each plan shows on the Master data screen.
IF OBJECT_ID(N'dbo.PlanMasterTable', N'U') IS NULL
CREATE TABLE dbo.PlanMasterTable (
    PlanId        INT NOT NULL CONSTRAINT FK_PlanMasterTable_Plan REFERENCES dbo.ProductPlan(PlanId),
    MasterTableId INT NOT NULL CONSTRAINT FK_PlanMasterTable_Table REFERENCES dbo.MasterTable(MasterTableId),
    SortOrder     INT NOT NULL CONSTRAINT DF_PlanMasterTable_Sort DEFAULT 0,
    CONSTRAINT PK_PlanMasterTable PRIMARY KEY (PlanId, MasterTableId)
);
GO

-- One row of master data; values are stored as JSON keyed by MasterColumn.Code.
IF OBJECT_ID(N'dbo.MasterRow', N'U') IS NULL
CREATE TABLE dbo.MasterRow (
    MasterRowId   BIGINT IDENTITY(1,1) CONSTRAINT PK_MasterRow PRIMARY KEY,
    MasterTableId INT NOT NULL CONSTRAINT FK_MasterRow_Table REFERENCES dbo.MasterTable(MasterTableId),
    RowJson       NVARCHAR(MAX) NOT NULL CONSTRAINT CK_MasterRow_Json CHECK (ISJSON(RowJson) = 1),
    CreatedUtc    DATETIME2(3) NOT NULL,
    CreatedBy     NVARCHAR(100) NULL,
    UpdatedUtc    DATETIME2(3) NULL,
    UpdatedBy     NVARCHAR(100) NULL
);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_MasterRow_Table')
CREATE INDEX IX_MasterRow_Table ON dbo.MasterRow (MasterTableId);
GO

-- State of the "Validate master data" button, one row per product.
IF OBJECT_ID(N'dbo.MasterValidation', N'U') IS NULL
CREATE TABLE dbo.MasterValidation (
    ProductId    INT NOT NULL CONSTRAINT PK_MasterValidation PRIMARY KEY
                 CONSTRAINT FK_MasterValidation_Product REFERENCES dbo.Product(ProductId),
    IsValid      BIT NOT NULL,
    ValidatedUtc DATETIME2(3) NULL,
    ValidatedBy  NVARCHAR(100) NULL
);
GO

-- ---------- Factors and result mapping ----------
-- A factor is one dropdown on the Factor selection screen. It reads its values from one
-- column of one master table and becomes one element in the request XML.
IF OBJECT_ID(N'dbo.Factor', N'U') IS NULL
CREATE TABLE dbo.Factor (
    FactorId         INT IDENTITY(1,1) CONSTRAINT PK_Factor PRIMARY KEY,
    PlanId           INT NOT NULL CONSTRAINT FK_Factor_Plan REFERENCES dbo.ProductPlan(PlanId),
    Code             NVARCHAR(50)  NOT NULL,
    Label            NVARCHAR(100) NOT NULL,
    XmlElement       NVARCHAR(100) NOT NULL,
    MasterTableId    INT NOT NULL CONSTRAINT FK_Factor_Table REFERENCES dbo.MasterTable(MasterTableId),
    MasterColumnCode NVARCHAR(50)  NOT NULL,
    SortOrder        INT NOT NULL CONSTRAINT DF_Factor_Sort DEFAULT 0,
    IsRequired       BIT NOT NULL CONSTRAINT DF_Factor_Req DEFAULT 1,
    CONSTRAINT UQ_Factor UNIQUE (PlanId, Code)
);
GO

-- "Other configured values" on the Result screen: label + XPath into the response.
IF OBJECT_ID(N'dbo.PlanResultField', N'U') IS NULL
CREATE TABLE dbo.PlanResultField (
    PlanResultFieldId INT IDENTITY(1,1) CONSTRAINT PK_PlanResultField PRIMARY KEY,
    PlanId            INT NOT NULL CONSTRAINT FK_PlanResultField_Plan REFERENCES dbo.ProductPlan(PlanId),
    Label             NVARCHAR(100) NOT NULL,
    XPath             NVARCHAR(400) NOT NULL,
    SortOrder         INT NOT NULL CONSTRAINT DF_PlanResultField_Sort DEFAULT 0
);
GO

-- ---------- Runtime data ----------
IF OBJECT_ID(N'dbo.AnalysisRun', N'U') IS NULL
CREATE TABLE dbo.AnalysisRun (
    AnalysisId   UNIQUEIDENTIFIER NOT NULL CONSTRAINT PK_AnalysisRun PRIMARY KEY,
    PlanId       INT NOT NULL CONSTRAINT FK_AnalysisRun_Plan REFERENCES dbo.ProductPlan(PlanId),
    UserName     NVARCHAR(100) NOT NULL,
    Status       NVARCHAR(20)  NOT NULL,     -- Succeeded | Failed
    Source       NVARCHAR(20)  NOT NULL,     -- Mock | Http
    RequestXml   NVARCHAR(MAX) NOT NULL,
    ResponseXml  NVARCHAR(MAX) NULL,
    Premium      DECIMAL(18,4) NULL,
    Currency     NVARCHAR(10)  NOT NULL,
    FactorsJson  NVARCHAR(MAX) NOT NULL,
    ResultsJson  NVARCHAR(MAX) NULL,
    ErrorMessage NVARCHAR(1000) NULL,
    CreatedUtc   DATETIME2(3) NOT NULL
);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_AnalysisRun_User')
CREATE INDEX IX_AnalysisRun_User ON dbo.AnalysisRun (UserName, CreatedUtc DESC);
GO

-- Bearer-token sessions. Only the SHA-256 hash of the token is stored.
IF OBJECT_ID(N'dbo.UserSession', N'U') IS NULL
CREATE TABLE dbo.UserSession (
    TokenHash   BINARY(32) NOT NULL CONSTRAINT PK_UserSession PRIMARY KEY,
    UserName    NVARCHAR(100) NOT NULL,
    DisplayName NVARCHAR(200) NOT NULL,
    CreatedUtc  DATETIME2(3) NOT NULL,
    ExpiresUtc  DATETIME2(3) NOT NULL
);
GO
