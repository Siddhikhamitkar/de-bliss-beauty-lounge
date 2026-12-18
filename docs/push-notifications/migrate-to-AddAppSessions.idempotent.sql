BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261218180802_AddAppSessions'
)
BEGIN
    CREATE TABLE [AppSessions] (
        [Id] uniqueidentifier NOT NULL,
        [UserId] uniqueidentifier NOT NULL,
        [FamilyId] uniqueidentifier NOT NULL,
        [TokenHash] nvarchar(128) NOT NULL,
        [SecurityStamp] nvarchar(64) NULL,
        [CreatedAt] datetimeoffset NOT NULL,
        [ExpiresAt] datetimeoffset NOT NULL,
        [EndedAt] datetimeoffset NULL,
        [EndReason] nvarchar(30) NULL,
        CONSTRAINT [PK_AppSessions] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_AppSessions_Users_UserId] FOREIGN KEY ([UserId]) REFERENCES [Users] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261218180802_AddAppSessions'
)
BEGIN
    CREATE INDEX [IX_AppSessions_FamilyId] ON [AppSessions] ([FamilyId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261218180802_AddAppSessions'
)
BEGIN
    CREATE UNIQUE INDEX [IX_AppSessions_TokenHash] ON [AppSessions] ([TokenHash]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261218180802_AddAppSessions'
)
BEGIN
    CREATE INDEX [IX_AppSessions_UserId] ON [AppSessions] ([UserId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261218180802_AddAppSessions'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261218180802_AddAppSessions', N'10.0.12');
END;

COMMIT;
GO

