USE HookBridge;
GO
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO
IF COL_LENGTH(N'dbo.Tenants',N'RetryIntervalsSeconds') IS NULL ALTER TABLE dbo.Tenants ADD RetryIntervalsSeconds nvarchar(200) NOT NULL CONSTRAINT DF_Tenants_RetryIntervalsSeconds DEFAULT N'30,120,600';
IF COL_LENGTH(N'dbo.Tenants',N'MaxDeliveryAttempts') IS NULL ALTER TABLE dbo.Tenants ADD MaxDeliveryAttempts int NOT NULL CONSTRAINT DF_Tenants_MaxDeliveryAttempts DEFAULT 4;
IF COL_LENGTH(N'dbo.Tenants',N'MonthlyEventLimit') IS NULL ALTER TABLE dbo.Tenants ADD MonthlyEventLimit int NOT NULL CONSTRAINT DF_Tenants_MonthlyEventLimit DEFAULT 100000;
IF COL_LENGTH(N'dbo.Tenants',N'StatusPageSlug') IS NULL ALTER TABLE dbo.Tenants ADD StatusPageSlug nvarchar(32) NOT NULL CONSTRAINT DF_Tenants_StatusPageSlug DEFAULT N'';
IF COL_LENGTH(N'dbo.ApiKeys',N'Environment') IS NULL ALTER TABLE dbo.ApiKeys ADD Environment nvarchar(40) NOT NULL CONSTRAINT DF_ApiKeys_Environment DEFAULT N'production';
IF COL_LENGTH(N'dbo.ApiKeys',N'AllowedIpAddresses') IS NULL ALTER TABLE dbo.ApiKeys ADD AllowedIpAddresses nvarchar(max) NOT NULL CONSTRAINT DF_ApiKeys_AllowedIpAddresses DEFAULT N'';
IF COL_LENGTH(N'dbo.ApiKeys',N'ExpiresAt') IS NULL ALTER TABLE dbo.ApiKeys ADD ExpiresAt datetime2 NULL;
IF COL_LENGTH(N'dbo.ApiKeys',N'LastUsedAt') IS NULL ALTER TABLE dbo.ApiKeys ADD LastUsedAt datetime2 NULL;
IF COL_LENGTH(N'dbo.WebhookEndpoints',N'Environment') IS NULL ALTER TABLE dbo.WebhookEndpoints ADD Environment nvarchar(40) NOT NULL CONSTRAINT DF_WebhookEndpoints_Environment DEFAULT N'production';
IF COL_LENGTH(N'dbo.WebhookEndpoints',N'RedactedFields') IS NULL ALTER TABLE dbo.WebhookEndpoints ADD RedactedFields nvarchar(max) NOT NULL CONSTRAINT DF_WebhookEndpoints_RedactedFields DEFAULT N'';
IF COL_LENGTH(N'dbo.WebhookEndpoints',N'AutoPauseFailureThreshold') IS NULL ALTER TABLE dbo.WebhookEndpoints ADD AutoPauseFailureThreshold int NOT NULL CONSTRAINT DF_WebhookEndpoints_AutoPauseFailureThreshold DEFAULT 5;
IF COL_LENGTH(N'dbo.WebhookEndpoints',N'ConsecutiveFailures') IS NULL ALTER TABLE dbo.WebhookEndpoints ADD ConsecutiveFailures int NOT NULL CONSTRAINT DF_WebhookEndpoints_ConsecutiveFailures DEFAULT 0;
IF COL_LENGTH(N'dbo.WebhookEndpoints',N'LastHealthCheckedAt') IS NULL ALTER TABLE dbo.WebhookEndpoints ADD LastHealthCheckedAt datetime2 NULL;
IF COL_LENGTH(N'dbo.WebhookEndpoints',N'LastHealthStatusCode') IS NULL ALTER TABLE dbo.WebhookEndpoints ADD LastHealthStatusCode int NULL;
IF COL_LENGTH(N'dbo.Events',N'Environment') IS NULL ALTER TABLE dbo.Events ADD Environment nvarchar(40) NOT NULL CONSTRAINT DF_Events_Environment DEFAULT N'production';
GO
IF OBJECT_ID(N'dbo.TenantEnvironments',N'U') IS NULL CREATE TABLE dbo.TenantEnvironments(Id uniqueidentifier NOT NULL CONSTRAINT PK_TenantEnvironments PRIMARY KEY,TenantId uniqueidentifier NOT NULL,Name nvarchar(40) NOT NULL,CreatedAt datetime2 NOT NULL CONSTRAINT DF_TenantEnvironments_CreatedAt DEFAULT SYSUTCDATETIME(),CONSTRAINT FK_TenantEnvironments_Tenants FOREIGN KEY(TenantId) REFERENCES dbo.Tenants(Id));
IF NOT EXISTS(SELECT 1 FROM sys.indexes WHERE name=N'UX_TenantEnvironments_Tenant_Name') CREATE UNIQUE INDEX UX_TenantEnvironments_Tenant_Name ON dbo.TenantEnvironments(TenantId,Name);
IF OBJECT_ID(N'dbo.EventSchemas',N'U') IS NULL CREATE TABLE dbo.EventSchemas(Id uniqueidentifier NOT NULL CONSTRAINT PK_EventSchemas PRIMARY KEY,TenantId uniqueidentifier NOT NULL,Environment nvarchar(40) NOT NULL,EventType nvarchar(200) NOT NULL,SchemaJson nvarchar(max) NOT NULL,UpdatedAt datetime2 NOT NULL,CONSTRAINT FK_EventSchemas_Tenants FOREIGN KEY(TenantId) REFERENCES dbo.Tenants(Id));
IF NOT EXISTS(SELECT 1 FROM sys.indexes WHERE name=N'UX_EventSchemas_Tenant_Environment_Type') CREATE UNIQUE INDEX UX_EventSchemas_Tenant_Environment_Type ON dbo.EventSchemas(TenantId,Environment,EventType);
IF OBJECT_ID(N'dbo.TenantInvitations',N'U') IS NULL CREATE TABLE dbo.TenantInvitations(Id uniqueidentifier NOT NULL CONSTRAINT PK_TenantInvitations PRIMARY KEY,TenantId uniqueidentifier NOT NULL,Email nvarchar(320) NOT NULL,Role nvarchar(30) NOT NULL,TokenHash char(64) NOT NULL,ExpiresAt datetime2 NOT NULL,AcceptedAt datetime2 NULL,CreatedAt datetime2 NOT NULL,CONSTRAINT FK_TenantInvitations_Tenants FOREIGN KEY(TenantId) REFERENCES dbo.Tenants(Id));
IF NOT EXISTS(SELECT 1 FROM sys.indexes WHERE name=N'UX_TenantInvitations_TokenHash') CREATE UNIQUE INDEX UX_TenantInvitations_TokenHash ON dbo.TenantInvitations(TokenHash);
IF OBJECT_ID(N'dbo.AuditLogs',N'U') IS NULL CREATE TABLE dbo.AuditLogs(Id uniqueidentifier NOT NULL CONSTRAINT PK_AuditLogs PRIMARY KEY,TenantId uniqueidentifier NOT NULL,UserId uniqueidentifier NULL,Action nvarchar(10) NOT NULL,Resource nvarchar(500) NOT NULL,StatusCode int NOT NULL,CreatedAt datetime2 NOT NULL,CONSTRAINT FK_AuditLogs_Tenants FOREIGN KEY(TenantId) REFERENCES dbo.Tenants(Id));
IF NOT EXISTS(SELECT 1 FROM sys.indexes WHERE name=N'IX_AuditLogs_Tenant_CreatedAt') CREATE INDEX IX_AuditLogs_Tenant_CreatedAt ON dbo.AuditLogs(TenantId,CreatedAt DESC);
IF OBJECT_ID(N'dbo.AlertSubscriptions',N'U') IS NULL CREATE TABLE dbo.AlertSubscriptions(Id uniqueidentifier NOT NULL CONSTRAINT PK_AlertSubscriptions PRIMARY KEY,TenantId uniqueidentifier NOT NULL,Channel nvarchar(20) NOT NULL,Destination nvarchar(2048) NOT NULL,IsActive bit NOT NULL CONSTRAINT DF_AlertSubscriptions_IsActive DEFAULT 1,CreatedAt datetime2 NOT NULL,CONSTRAINT FK_AlertSubscriptions_Tenants FOREIGN KEY(TenantId) REFERENCES dbo.Tenants(Id));
IF NOT EXISTS(SELECT 1 FROM sys.indexes WHERE name=N'UX_Tenants_StatusPageSlug') CREATE UNIQUE INDEX UX_Tenants_StatusPageSlug ON dbo.Tenants(StatusPageSlug) WHERE StatusPageSlug<>N'';
IF EXISTS(SELECT 1 FROM sys.indexes WHERE object_id=OBJECT_ID(N'dbo.Events') AND name=N'UX_Events_Tenant_Idempotency') DROP INDEX UX_Events_Tenant_Idempotency ON dbo.Events;
IF NOT EXISTS(SELECT 1 FROM sys.indexes WHERE object_id=OBJECT_ID(N'dbo.Events') AND name=N'UX_Events_Tenant_Environment_Idempotency') CREATE UNIQUE INDEX UX_Events_Tenant_Environment_Idempotency ON dbo.Events(TenantId,Environment,IdempotencyKey);
IF NOT EXISTS(SELECT 1 FROM dbo.TenantEnvironments) INSERT INTO dbo.TenantEnvironments(Id,TenantId,Name) SELECT NEWID(),t.Id,n.Name FROM dbo.Tenants t CROSS JOIN (VALUES(N'production'),(N'staging'),(N'development')) n(Name) WHERE NOT EXISTS(SELECT 1 FROM dbo.TenantEnvironments e WHERE e.TenantId=t.Id AND e.Name=n.Name);
GO
