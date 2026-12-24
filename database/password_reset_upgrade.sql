USE HookBridge;
GO
IF OBJECT_ID(N'dbo.PasswordResetTokens',N'U') IS NULL
BEGIN
    CREATE TABLE dbo.PasswordResetTokens
    (
        Id uniqueidentifier NOT NULL CONSTRAINT PK_PasswordResetTokens PRIMARY KEY,
        UserId uniqueidentifier NOT NULL,
        TokenHash char(64) NOT NULL,
        ExpiresAt datetime2 NOT NULL,
        UsedAt datetime2 NULL,
        CreatedAt datetime2 NOT NULL,
        CONSTRAINT FK_PasswordResetTokens_Users FOREIGN KEY(UserId) REFERENCES dbo.Users(Id)
    );
    CREATE UNIQUE INDEX UX_PasswordResetTokens_TokenHash ON dbo.PasswordResetTokens(TokenHash);
END;
GO
