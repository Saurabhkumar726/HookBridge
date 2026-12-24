USE HookBridge;
GO
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO
IF COL_LENGTH('dbo.Tenants','MaxEventSizeBytes') IS NULL ALTER TABLE dbo.Tenants ADD MaxEventSizeBytes int NOT NULL CONSTRAINT DF_Tenants_MaxEventSizeBytes DEFAULT 262144;
IF COL_LENGTH('dbo.Tenants','BillingPlan') IS NULL ALTER TABLE dbo.Tenants ADD BillingPlan nvarchar(30) NOT NULL CONSTRAINT DF_Tenants_BillingPlan DEFAULT 'free';
IF COL_LENGTH('dbo.Tenants','BillingCustomerId') IS NULL ALTER TABLE dbo.Tenants ADD BillingCustomerId nvarchar(200) NOT NULL CONSTRAINT DF_Tenants_BillingCustomerId DEFAULT '';
IF COL_LENGTH('dbo.ApiKeys','RateLimitPerMinute') IS NULL ALTER TABLE dbo.ApiKeys ADD RateLimitPerMinute int NOT NULL CONSTRAINT DF_ApiKeys_RateLimit DEFAULT 60;
IF COL_LENGTH('dbo.Users','RolePermissionsJson') IS NULL ALTER TABLE dbo.Users ADD RolePermissionsJson nvarchar(max) NOT NULL CONSTRAINT DF_Users_RolePermissionsJson DEFAULT '[]';
IF COL_LENGTH('dbo.Users','MfaSecret') IS NULL ALTER TABLE dbo.Users ADD MfaSecret nvarchar(128) NOT NULL CONSTRAINT DF_Users_MfaSecret DEFAULT '';
IF COL_LENGTH('dbo.Users','MfaEnabled') IS NULL ALTER TABLE dbo.Users ADD MfaEnabled bit NOT NULL CONSTRAINT DF_Users_MfaEnabled DEFAULT 0;
IF COL_LENGTH('dbo.Users','MfaBackupCodeHashes') IS NULL ALTER TABLE dbo.Users ADD MfaBackupCodeHashes nvarchar(max) NOT NULL CONSTRAINT DF_Users_MfaBackupCodeHashes DEFAULT '';
IF COL_LENGTH('dbo.WebhookEndpoints','RetryIntervalsSeconds') IS NULL ALTER TABLE dbo.WebhookEndpoints ADD RetryIntervalsSeconds nvarchar(200) NOT NULL CONSTRAINT DF_Endpoints_RetryIntervals DEFAULT '';
IF COL_LENGTH('dbo.WebhookEndpoints','AcceptedStatusCodes') IS NULL ALTER TABLE dbo.WebhookEndpoints ADD AcceptedStatusCodes nvarchar(200) NOT NULL CONSTRAINT DF_Endpoints_AcceptedStatus DEFAULT '200-299';
IF COL_LENGTH('dbo.WebhookEndpoints','PauseStartUtc') IS NULL ALTER TABLE dbo.WebhookEndpoints ADD PauseStartUtc datetime2 NULL;
IF COL_LENGTH('dbo.WebhookEndpoints','PauseEndUtc') IS NULL ALTER TABLE dbo.WebhookEndpoints ADD PauseEndUtc datetime2 NULL;
IF COL_LENGTH('dbo.WebhookEndpoints','PreviousSigningSecret') IS NULL ALTER TABLE dbo.WebhookEndpoints ADD PreviousSigningSecret nvarchar(256) NOT NULL CONSTRAINT DF_Endpoints_PreviousSecret DEFAULT '';
IF COL_LENGTH('dbo.WebhookEndpoints','PreviousSigningSecretExpiresAt') IS NULL ALTER TABLE dbo.WebhookEndpoints ADD PreviousSigningSecretExpiresAt datetime2 NULL;
GO
IF OBJECT_ID('dbo.DeliveryAttempts','U') IS NULL CREATE TABLE dbo.DeliveryAttempts(Id uniqueidentifier NOT NULL CONSTRAINT PK_DeliveryAttempts PRIMARY KEY,TenantId uniqueidentifier NOT NULL,DeliveryId uniqueidentifier NOT NULL,AttemptNumber int NOT NULL,HttpStatusCode int NULL,LatencyMs int NULL,RequestBody nvarchar(max) NOT NULL CONSTRAINT DF_DeliveryAttempts_RequestBody DEFAULT '',RequestHeaders nvarchar(max) NOT NULL CONSTRAINT DF_DeliveryAttempts_RequestHeaders DEFAULT '',ResponseBody nvarchar(2000) NULL,ResponseHeaders nvarchar(max) NULL,Error nvarchar(2000) NOT NULL CONSTRAINT DF_DeliveryAttempts_Error DEFAULT '',CreatedAt datetime2 NOT NULL,CONSTRAINT FK_DeliveryAttempts_Tenants FOREIGN KEY(TenantId) REFERENCES dbo.Tenants(Id),CONSTRAINT FK_DeliveryAttempts_Deliveries FOREIGN KEY(DeliveryId) REFERENCES dbo.WebhookDeliveries(Id));
IF COL_LENGTH('dbo.DeliveryAttempts','RequestBody') IS NULL ALTER TABLE dbo.DeliveryAttempts ADD RequestBody nvarchar(max) NOT NULL CONSTRAINT DF_DeliveryAttempts_RequestBody DEFAULT '';
IF COL_LENGTH('dbo.DeliveryAttempts','RequestHeaders') IS NULL ALTER TABLE dbo.DeliveryAttempts ADD RequestHeaders nvarchar(max) NOT NULL CONSTRAINT DF_DeliveryAttempts_RequestHeaders DEFAULT '';
IF NOT EXISTS(SELECT 1 FROM sys.indexes WHERE name='IX_DeliveryAttempts_Tenant_Delivery_Created') CREATE INDEX IX_DeliveryAttempts_Tenant_Delivery_Created ON dbo.DeliveryAttempts(TenantId,DeliveryId,CreatedAt DESC);
IF OBJECT_ID('dbo.ApiKeyRateWindows','U') IS NULL CREATE TABLE dbo.ApiKeyRateWindows(ApiKeyId uniqueidentifier NOT NULL,WindowStart datetime2 NOT NULL,RequestCount int NOT NULL,CONSTRAINT PK_ApiKeyRateWindows PRIMARY KEY(ApiKeyId,WindowStart),CONSTRAINT FK_ApiKeyRateWindows_ApiKeys FOREIGN KEY(ApiKeyId) REFERENCES dbo.ApiKeys(Id) ON DELETE CASCADE);
IF OBJECT_ID('dbo.OperationalAlertRules','U') IS NULL CREATE TABLE dbo.OperationalAlertRules(Id uniqueidentifier NOT NULL CONSTRAINT PK_OperationalAlertRules PRIMARY KEY,TenantId uniqueidentifier NOT NULL,Metric nvarchar(40) NOT NULL,Threshold decimal(8,2) NOT NULL,IsActive bit NOT NULL CONSTRAINT DF_OperationalAlertRules_IsActive DEFAULT 1,CreatedAt datetime2 NOT NULL,CONSTRAINT FK_OperationalAlertRules_Tenants FOREIGN KEY(TenantId) REFERENCES dbo.Tenants(Id));
IF OBJECT_ID('dbo.EndpointRevisions','U') IS NULL CREATE TABLE dbo.EndpointRevisions(Id uniqueidentifier NOT NULL CONSTRAINT PK_EndpointRevisions PRIMARY KEY,TenantId uniqueidentifier NOT NULL,EndpointId uniqueidentifier NOT NULL,SnapshotJson nvarchar(max) NOT NULL,CreatedAt datetime2 NOT NULL,CONSTRAINT FK_EndpointRevisions_Tenants FOREIGN KEY(TenantId) REFERENCES dbo.Tenants(Id),CONSTRAINT FK_EndpointRevisions_Endpoints FOREIGN KEY(EndpointId) REFERENCES dbo.WebhookEndpoints(Id));
IF NOT EXISTS(SELECT 1 FROM sys.indexes WHERE name='IX_EndpointRevisions_Tenant_Endpoint_Created') CREATE INDEX IX_EndpointRevisions_Tenant_Endpoint_Created ON dbo.EndpointRevisions(TenantId,EndpointId,CreatedAt DESC);
IF OBJECT_ID('dbo.FederatedIdentities','U') IS NULL CREATE TABLE dbo.FederatedIdentities(Id uniqueidentifier NOT NULL CONSTRAINT PK_FederatedIdentities PRIMARY KEY,UserId uniqueidentifier NOT NULL,Provider nvarchar(80) NOT NULL,Subject nvarchar(300) NOT NULL,CONSTRAINT FK_FederatedIdentities_Users FOREIGN KEY(UserId) REFERENCES dbo.Users(Id));
IF NOT EXISTS(SELECT 1 FROM sys.indexes WHERE name='UX_FederatedIdentities_Provider_Subject') CREATE UNIQUE INDEX UX_FederatedIdentities_Provider_Subject ON dbo.FederatedIdentities(Provider,Subject);
GO
