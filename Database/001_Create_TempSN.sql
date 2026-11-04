USE [fic_smt_db];
GO

SET ANSI_NULLS ON;
SET ANSI_PADDING ON;
SET ANSI_WARNINGS ON;
SET ARITHABORT ON;
SET CONCAT_NULL_YIELDS_NULL ON;
SET QUOTED_IDENTIFIER ON;
SET NUMERIC_ROUNDABORT OFF;
GO

-- 僅在資料表不存在時建立，不變更既有資料表。
IF OBJECT_ID(N'dbo.TempSN', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.TempSN
    (
        station       NVARCHAR(50)  NOT NULL,  -- 站位：wip.sn_st_prop 原值（包含狀態碼）
        sn_no         NVARCHAR(100) NOT NULL,  -- SN 號：wip.sn_no
        model         NVARCHAR(100) NOT NULL,  -- 機種：mo.model
        mo_no         NVARCHAR(50)  NOT NULL,  -- 工令：wip.mo_no
        scan_datetime DATETIME2(3)  NOT NULL
            CONSTRAINT DF_TempSN_scan_datetime DEFAULT (SYSDATETIME()),
        emp_no        NVARCHAR(50)  NOT NULL,  -- 工號：employee.emp_no
        str1          NVARCHAR(255) NULL
            CONSTRAINT DF_TempSN_str1 DEFAULT (N''),
        str2          NVARCHAR(255) NULL
            CONSTRAINT DF_TempSN_str2 DEFAULT (N''),
        -- 保留站位原值；五碼格式以前四碼作為實際站位。
        station_key AS (CONVERT(NVARCHAR(50), CASE WHEN LEN(LTRIM(RTRIM(station))) = 5
            THEN LEFT(LTRIM(RTRIM(station)), 4) ELSE LTRIM(RTRIM(station)) END)) PERSISTED
    );

    -- 同一 SN 在同一站位只記錄一次；不同站位可以再次記錄。
    CREATE UNIQUE CLUSTERED INDEX UX_TempSN_station_sn_no
        ON dbo.TempSN (station, sn_no);

    CREATE UNIQUE NONCLUSTERED INDEX UX_TempSN_actual_station_sn
        ON dbo.TempSN (station_key, sn_no);
    CREATE UNIQUE NONCLUSTERED INDEX UX_TempSN_request
        ON dbo.TempSN (str1) WHERE str1 IS NOT NULL AND str1 <> N'';
    CREATE NONCLUSTERED INDEX IX_TempSN_sn_time
        ON dbo.TempSN (sn_no, scan_datetime DESC);

    PRINT N'dbo.TempSN 建立完成。';
END
ELSE
BEGIN
    PRINT N'dbo.TempSN 已存在，未執行任何變更；升級 1.1 請執行 003 腳本。';
END;
GO
