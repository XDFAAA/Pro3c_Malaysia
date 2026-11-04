USE [FIC_SMT_DB];
GO
SET XACT_ABORT ON;
SET ANSI_NULLS ON;
SET ANSI_PADDING ON;
SET ANSI_WARNINGS ON;
SET ARITHABORT ON;
SET CONCAT_NULL_YIELDS_NULL ON;
SET QUOTED_IDENTIFIER ON;
SET NUMERIC_ROUNDABORT OFF;
GO

-- 請在暫停所有 TempSN 掃描端後執行。此腳本不會刪除、合併或改寫任何記錄。
-- str1：TSN: + 32 碼 GUID 操作編號；str2：1.1.1 起記錄 SQL Server 所識別的客戶端 IP。
BEGIN TRY
    BEGIN TRANSACTION;
    IF OBJECT_ID(N'dbo.TempSN', N'U') IS NULL
        RAISERROR(N'TempSN 不存在，請先執行 001 建表腳本。', 16, 1);

    -- 鎖定目標表直到升級結束，避免檢查完成後又加入衝突資料。
    DECLARE @rows BIGINT;
    SELECT @rows = COUNT_BIG(*) FROM dbo.TempSN WITH (TABLOCKX, HOLDLOCK);

    IF EXISTS
    (
        SELECT sn_no FROM dbo.TempSN
        GROUP BY CASE WHEN LEN(LTRIM(RTRIM(station))) = 5
            THEN LEFT(LTRIM(RTRIM(station)), 4) ELSE LTRIM(RTRIM(station)) END, sn_no
        HAVING COUNT_BIG(*) > 1
    )
    BEGIN
        ;WITH conflicts AS
        (
            SELECT station, sn_no, model, mo_no, scan_datetime, emp_no,
                COUNT_BIG(*) OVER (PARTITION BY
                    CASE WHEN LEN(LTRIM(RTRIM(station))) = 5
                        THEN LEFT(LTRIM(RTRIM(station)), 4) ELSE LTRIM(RTRIM(station)) END, sn_no) AS conflict_count
            FROM dbo.TempSN
        )
        SELECT TOP (1000) * FROM conflicts WHERE conflict_count > 1 ORDER BY sn_no, scan_datetime;
        RAISERROR(N'存在同一 SN／實際站位的歷史衝突。升級已停止，請確認以上資料；未刪除任何記錄。', 16, 1);
    END;
    IF EXISTS (SELECT str1 FROM dbo.TempSN WHERE str1 IS NOT NULL AND str1 <> N'' GROUP BY str1 HAVING COUNT_BIG(*) > 1)
    BEGIN
        SELECT str1, COUNT_BIG(*) AS conflict_count FROM dbo.TempSN
        WHERE str1 IS NOT NULL AND str1 <> N'' GROUP BY str1 HAVING COUNT_BIG(*) > 1;
        RAISERROR(N'str1 存在重複非空值，請先確認預留欄位用途；未修改資料。', 16, 1);
    END;
    IF COL_LENGTH(N'dbo.TempSN', N'str1') <> 510 OR COL_LENGTH(N'dbo.TempSN', N'str2') <> 510
        RAISERROR(N'str1／str2 長度與 NVARCHAR(255) 不符，請先核對結構。', 16, 1);
    IF EXISTS (SELECT 1 FROM sys.columns WHERE object_id=OBJECT_ID(N'dbo.TempSN') AND name IN (N'str1',N'str2') AND TYPE_NAME(system_type_id)<>N'nvarchar')
        RAISERROR(N'str1／str2 型別不是 NVARCHAR，請先核對結構。', 16, 1);

    IF EXISTS (SELECT 1 FROM sys.columns WHERE object_id=OBJECT_ID(N'dbo.TempSN') AND name=N'str1' AND is_nullable=0)
        ALTER TABLE dbo.TempSN ALTER COLUMN str1 NVARCHAR(255) NULL;
    IF EXISTS (SELECT 1 FROM sys.columns WHERE object_id=OBJECT_ID(N'dbo.TempSN') AND name=N'str2' AND is_nullable=0)
        ALTER TABLE dbo.TempSN ALTER COLUMN str2 NVARCHAR(255) NULL;
    IF COL_LENGTH(N'dbo.TempSN', N'station_key') IS NULL
        EXEC(N'ALTER TABLE dbo.TempSN ADD station_key AS (CONVERT(NVARCHAR(50), CASE WHEN LEN(LTRIM(RTRIM(station))) = 5 THEN LEFT(LTRIM(RTRIM(station)),4) ELSE LTRIM(RTRIM(station)) END)) PERSISTED;');
    IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id=OBJECT_ID(N'dbo.TempSN') AND name=N'UX_TempSN_actual_station_sn')
        EXEC(N'CREATE UNIQUE NONCLUSTERED INDEX UX_TempSN_actual_station_sn ON dbo.TempSN(station_key,sn_no);');
    IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id=OBJECT_ID(N'dbo.TempSN') AND name=N'UX_TempSN_request')
        EXEC(N'CREATE UNIQUE NONCLUSTERED INDEX UX_TempSN_request ON dbo.TempSN(str1) WHERE str1 IS NOT NULL AND str1 <> N'''';');
    IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id=OBJECT_ID(N'dbo.TempSN') AND name=N'IX_TempSN_sn_time')
        CREATE NONCLUSTERED INDEX IX_TempSN_sn_time ON dbo.TempSN(sn_no,scan_datetime DESC);
    COMMIT TRANSACTION;
    PRINT N'1.1 結構升級完成，既有記錄均保留。';
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
    DECLARE @message NVARCHAR(4000);
    SET @message = ERROR_MESSAGE();
    RAISERROR(N'%s',16,1,@message);
END CATCH;
GO
