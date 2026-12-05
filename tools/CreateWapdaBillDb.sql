-- Preferred long-term setup (run as SQL admin / dbcreator):
-- Currently login 'devlix' cannot CREATE DATABASE, so the app uses
-- existing database Db_DogZora with schema [wapdabill] until this runs.

IF DB_ID(N'WapdaBill') IS NULL
BEGIN
    CREATE DATABASE [WapdaBill];
END
GO

ALTER AUTHORIZATION ON DATABASE::[WapdaBill] TO [devlix];
GO

USE [WapdaBill];
GO

IF NOT EXISTS (
    SELECT 1
    FROM sys.database_principals dp
    INNER JOIN sys.database_role_members rm ON dp.principal_id = rm.member_principal_id
    INNER JOIN sys.database_principals role ON role.principal_id = rm.role_principal_id
    WHERE dp.name = N'devlix' AND role.name = N'db_owner')
BEGIN
    ALTER ROLE [db_owner] ADD MEMBER [devlix];
END
GO

-- After this exists, update ConnectionStrings:Default Database=WapdaBill
-- (schema wapdabill still applies; or remove HasDefaultSchema if you prefer dbo).
