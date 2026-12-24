using HookBridge.API.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace HookBridge.API.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("202612230001_InitialCreate")]
public sealed class InitialCreate : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("CREATE TABLE Tenants (Id uniqueidentifier NOT NULL CONSTRAINT PK_Tenants PRIMARY KEY, Name nvarchar(200) NOT NULL, CreatedAt datetime2 NOT NULL);");
        migrationBuilder.Sql("CREATE TABLE Users (Id uniqueidentifier NOT NULL CONSTRAINT PK_Users PRIMARY KEY, TenantId uniqueidentifier NOT NULL, Email nvarchar(320) NOT NULL, PasswordHash nvarchar(200) NOT NULL, Role nvarchar(30) NOT NULL, CreatedAt datetime2 NOT NULL, CONSTRAINT FK_Users_Tenants FOREIGN KEY (TenantId) REFERENCES Tenants(Id)); CREATE UNIQUE INDEX UX_Users_Email ON Users(Email);");
        migrationBuilder.Sql("CREATE TABLE RefreshTokens (Id uniqueidentifier NOT NULL CONSTRAINT PK_RefreshTokens PRIMARY KEY, UserId uniqueidentifier NOT NULL, TokenHash char(64) NOT NULL, ExpiresAt datetime2 NOT NULL, RevokedAt datetime2 NULL, CONSTRAINT FK_RefreshTokens_Users FOREIGN KEY (UserId) REFERENCES Users(Id)); CREATE UNIQUE INDEX UX_RefreshTokens_TokenHash ON RefreshTokens(TokenHash);");
        migrationBuilder.Sql("CREATE TABLE ApiKeys (Id uniqueidentifier NOT NULL CONSTRAINT PK_ApiKeys PRIMARY KEY, TenantId uniqueidentifier NOT NULL, Name nvarchar(120) NOT NULL, KeyPrefix varchar(12) NOT NULL, KeyHash char(64) NOT NULL, Scopes nvarchar(500) NOT NULL, CreatedAt datetime2 NOT NULL, RevokedAt datetime2 NULL, CONSTRAINT FK_ApiKeys_Tenants FOREIGN KEY (TenantId) REFERENCES Tenants(Id)); CREATE UNIQUE INDEX UX_ApiKeys_KeyHash ON ApiKeys(KeyHash);");
        migrationBuilder.Sql("CREATE TABLE WebhookEndpoints (Id uniqueidentifier NOT NULL CONSTRAINT PK_WebhookEndpoints PRIMARY KEY, TenantId uniqueidentifier NOT NULL, Name nvarchar(120) NOT NULL, Url nvarchar(2048) NOT NULL, SigningSecret nvarchar(200) NOT NULL, EventTypes nvarchar(max) NOT NULL, IsActive bit NOT NULL, CreatedAt datetime2 NOT NULL, CONSTRAINT FK_WebhookEndpoints_Tenants FOREIGN KEY (TenantId) REFERENCES Tenants(Id));");
        migrationBuilder.Sql("CREATE TABLE Events (Id uniqueidentifier NOT NULL CONSTRAINT PK_Events PRIMARY KEY, TenantId uniqueidentifier NOT NULL, IdempotencyKey nvarchar(200) NOT NULL, Type nvarchar(200) NOT NULL, PayloadJson nvarchar(max) NOT NULL, CreatedAt datetime2 NOT NULL, CONSTRAINT FK_Events_Tenants FOREIGN KEY (TenantId) REFERENCES Tenants(Id)); CREATE UNIQUE INDEX UX_Events_Tenant_Idempotency ON Events(TenantId, IdempotencyKey);");
        migrationBuilder.Sql("CREATE TABLE WebhookDeliveries (Id uniqueidentifier NOT NULL CONSTRAINT PK_WebhookDeliveries PRIMARY KEY, TenantId uniqueidentifier NOT NULL, EventRecordId uniqueidentifier NOT NULL, EndpointId uniqueidentifier NOT NULL, Status nvarchar(30) NOT NULL, AttemptCount int NOT NULL, HttpStatusCode int NULL, LatencyMs int NULL, ResponseBody nvarchar(2000) NULL, ResponseHeaders nvarchar(max) NULL, CreatedAt datetime2 NOT NULL, NextRetryAt datetime2 NOT NULL, CompletedAt datetime2 NULL, CONSTRAINT FK_Deliveries_Tenants FOREIGN KEY (TenantId) REFERENCES Tenants(Id), CONSTRAINT FK_Deliveries_Events FOREIGN KEY (EventRecordId) REFERENCES Events(Id), CONSTRAINT FK_Deliveries_Endpoints FOREIGN KEY (EndpointId) REFERENCES WebhookEndpoints(Id)); CREATE INDEX IX_WebhookDeliveries_Status_NextRetryAt ON WebhookDeliveries(Status, NextRetryAt); CREATE INDEX IX_WebhookDeliveries_Tenant_CreatedAt ON WebhookDeliveries(TenantId, CreatedAt DESC);");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("DROP TABLE WebhookDeliveries; DROP TABLE Events; DROP TABLE WebhookEndpoints; DROP TABLE ApiKeys; DROP TABLE RefreshTokens; DROP TABLE Users; DROP TABLE Tenants;");
    }
}
