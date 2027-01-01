-- Compte SQL de l'API sur le serveur de test : lecture et écriture des données, aucun droit sur le schéma.
-- Variables fournies par l'environnement de sqlcmd : APP_DB, APP_USER, APP_PASSWORD. Peut être relancé sans risque.
:on error exit
IF SUSER_ID(N'$(APP_USER)') IS NULL
    CREATE LOGIN [$(APP_USER)] WITH PASSWORD = N'$(APP_PASSWORD)';
ELSE
    ALTER LOGIN [$(APP_USER)] WITH PASSWORD = N'$(APP_PASSWORD)';
GO
USE [$(APP_DB)];
GO
IF USER_ID(N'$(APP_USER)') IS NULL CREATE USER [$(APP_USER)] FOR LOGIN [$(APP_USER)];
ALTER ROLE db_datareader ADD MEMBER [$(APP_USER)];
ALTER ROLE db_datawriter ADD MEMBER [$(APP_USER)];
GO
