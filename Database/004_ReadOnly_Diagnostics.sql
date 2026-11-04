USE [FIC_SMT_DB];
GO
-- 僅讀取結構、索引與權限，不修改任何資料。
SELECT t.name AS table_name,c.name AS column_name,ty.name AS data_type,c.max_length,c.is_nullable
FROM sys.tables t JOIN sys.columns c ON c.object_id=t.object_id
JOIN sys.types ty ON ty.user_type_id=c.user_type_id
WHERE t.schema_id=SCHEMA_ID(N'dbo') AND t.name IN (N'employee',N'wip',N'mo',N'TempSN')
ORDER BY t.name,c.column_id;

SELECT t.name AS table_name,i.name AS index_name,i.is_unique,i.is_disabled,c.name AS column_name,ic.key_ordinal
FROM sys.tables t JOIN sys.indexes i ON i.object_id=t.object_id
JOIN sys.index_columns ic ON ic.object_id=i.object_id AND ic.index_id=i.index_id
JOIN sys.columns c ON c.object_id=ic.object_id AND c.column_id=ic.column_id
WHERE t.schema_id=SCHEMA_ID(N'dbo') AND t.name IN (N'employee',N'wip',N'mo',N'TempSN') AND ic.key_ordinal>0
ORDER BY t.name,i.index_id,ic.key_ordinal;

SELECT HAS_PERMS_BY_NAME(N'dbo.TempSN',N'OBJECT',N'SELECT') AS can_read_records,
       HAS_PERMS_BY_NAME(N'dbo.TempSN',N'OBJECT',N'INSERT') AS can_insert_records;
SELECT name,is_disabled FROM sys.triggers WHERE parent_id=OBJECT_ID(N'dbo.TempSN');
GO
