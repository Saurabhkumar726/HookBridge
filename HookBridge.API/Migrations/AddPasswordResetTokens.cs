using HookBridge.API.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace HookBridge.API.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("202612230002_AddPasswordResetTokens")]
public sealed class AddPasswordResetTokens : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("CREATE TABLE PasswordResetTokens (Id uniqueidentifier NOT NULL CONSTRAINT PK_PasswordResetTokens PRIMARY KEY, UserId uniqueidentifier NOT NULL, TokenHash char(64) NOT NULL, ExpiresAt datetime2 NOT NULL, UsedAt datetime2 NULL, CreatedAt datetime2 NOT NULL, CONSTRAINT FK_PasswordResetTokens_Users FOREIGN KEY (UserId) REFERENCES Users(Id)); CREATE UNIQUE INDEX UX_PasswordResetTokens_TokenHash ON PasswordResetTokens(TokenHash);");
    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("DROP TABLE PasswordResetTokens;");
}
