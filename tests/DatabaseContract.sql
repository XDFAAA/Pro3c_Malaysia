-- 僅使用目前連線的 #暫存表；不建立或寫入任何正式業務表。
SET NOCOUNT ON;
SET ANSI_NULLS ON;
SET ANSI_PADDING ON;
SET ANSI_WARNINGS ON;
SET ARITHABORT ON;
SET CONCAT_NULL_YIELDS_NULL ON;
SET QUOTED_IDENTIFIER ON;
SET NUMERIC_ROUNDABORT OFF;

CREATE TABLE #TempSNContract
(
    station NVARCHAR(50) NOT NULL,
    sn_no NVARCHAR(100) NOT NULL,
    model NVARCHAR(100) NOT NULL,
    mo_no NVARCHAR(50) NOT NULL,
    scan_datetime DATETIME2(3) NOT NULL DEFAULT SYSDATETIME(),
    emp_no NVARCHAR(50) NOT NULL,
    str1 NVARCHAR(255) NULL DEFAULT N'',
    str2 NVARCHAR(255) NULL DEFAULT N'',
    station_key AS (CONVERT(NVARCHAR(50),CASE WHEN LEN(LTRIM(RTRIM(station)))=5
        THEN LEFT(LTRIM(RTRIM(station)),4) ELSE LTRIM(RTRIM(station)) END)) PERSISTED
);
CREATE UNIQUE CLUSTERED INDEX UX_raw ON #TempSNContract(station,sn_no);
CREATE UNIQUE NONCLUSTERED INDEX UX_actual ON #TempSNContract(station_key,sn_no);
CREATE UNIQUE NONCLUSTERED INDEX UX_request ON #TempSNContract(str1) WHERE str1 IS NOT NULL AND str1<>N'';
CREATE NONCLUSTERED INDEX IX_sn ON #TempSNContract(sn_no,scan_datetime DESC);

CREATE TABLE #ContractResults (test_name NVARCHAR(100) NOT NULL, passed BIT NOT NULL);
INSERT #TempSNContract(station,sn_no,model,mo_no,emp_no,str1,str2)
VALUES(N'PLFSG',N'SN001',N'TEST',N'TESTMO',N'E001',N'TSN:11111111111111111111111111111111',N'TEST-PC');
INSERT #ContractResults VALUES(N'first_insert',1);

BEGIN TRY
    INSERT #TempSNContract(station,sn_no,model,mo_no,emp_no,str1)
    VALUES(N'PLFSF',N'SN001',N'TEST',N'TESTMO',N'E001',N'TSN:22222222222222222222222222222222');
    INSERT #ContractResults VALUES(N'same_actual_station_different_status_rejected',0);
END TRY
BEGIN CATCH
    INSERT #ContractResults VALUES(N'same_actual_station_different_status_rejected',CASE WHEN ERROR_NUMBER() IN (2601,2627) THEN 1 ELSE 0 END);
END CATCH;

INSERT #TempSNContract(station,sn_no,model,mo_no,emp_no,str1)
VALUES(N'PLFTG',N'SN001',N'TEST',N'TESTMO',N'E001',N'TSN:22222222222222222222222222222222');
INSERT #ContractResults VALUES(N'different_station_allowed',1);
INSERT #ContractResults SELECT N'distinct_sn_count_not_row_count',CASE WHEN COUNT_BIG(*)=2 AND COUNT_BIG(DISTINCT sn_no)=1 THEN 1 ELSE 0 END FROM #TempSNContract;

BEGIN TRY
    INSERT #TempSNContract(station,sn_no,model,mo_no,emp_no,str1)
    VALUES(N'PLFSG',N'SN002',N'TEST',N'TESTMO',N'E001',N'TSN:11111111111111111111111111111111');
    INSERT #ContractResults VALUES(N'operation_id_unique',0);
END TRY
BEGIN CATCH
    INSERT #ContractResults VALUES(N'operation_id_unique',CASE WHEN ERROR_NUMBER() IN (2601,2627) THEN 1 ELSE 0 END);
END CATCH;

INSERT #TempSNContract(station,sn_no,model,mo_no,emp_no,str1,str2)
VALUES(N'PLFSG',N'SN002',N'TEST',N'TESTMO',N'E001',NULL,NULL);
INSERT #TempSNContract(station,sn_no,model,mo_no,emp_no,str1,str2)
VALUES(N'PLFSG',N'SN003',N'TEST',N'TESTMO',N'E001',NULL,NULL);
INSERT #ContractResults SELECT N'multiple_null_reserved_values_allowed',CASE WHEN COUNT_BIG(*)=2 THEN 1 ELSE 0 END FROM #TempSNContract WHERE str1 IS NULL AND str2 IS NULL;

INSERT #TempSNContract(station,sn_no,model,mo_no,emp_no)
VALUES(N'PLFSG',N'SN004',N'TEST',N'TESTMO',N'E001');
INSERT #TempSNContract(station,sn_no,model,mo_no,emp_no)
VALUES(N'PLFSG',N'SN005',N'TEST',N'TESTMO',N'E001');
INSERT #ContractResults SELECT N'multiple_empty_reserved_values_allowed',CASE WHEN COUNT_BIG(*)=2 THEN 1 ELSE 0 END FROM #TempSNContract WHERE str1=N'';

INSERT #ContractResults SELECT N'read_original_operation',CASE WHEN COUNT_BIG(*)=1 AND MIN(station)=N'PLFSG' THEN 1 ELSE 0 END FROM #TempSNContract WHERE str1=N'TSN:11111111111111111111111111111111';
INSERT #ContractResults SELECT N'final_global_distinct_sn_count',CASE WHEN COUNT_BIG(DISTINCT sn_no)=5 THEN 1 ELSE 0 END FROM #TempSNContract;
SELECT test_name,passed FROM #ContractResults ORDER BY test_name;
IF EXISTS(SELECT 1 FROM #ContractResults WHERE passed=0)
    RAISERROR(N'暫存表整合檢查失敗。',16,1);
