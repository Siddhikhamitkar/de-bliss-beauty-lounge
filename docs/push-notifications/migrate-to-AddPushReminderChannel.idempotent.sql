IF OBJECT_ID(N'[__EFMigrationsHistory]') IS NULL
BEGIN
    CREATE TABLE [__EFMigrationsHistory] (
        [MigrationId] nvarchar(150) NOT NULL,
        [ProductVersion] nvarchar(32) NOT NULL,
        CONSTRAINT [PK___EFMigrationsHistory] PRIMARY KEY ([MigrationId])
    );
END;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261003140708_InitialCreate'
)
BEGIN
    CREATE TABLE [Roles] (
        [Id] uniqueidentifier NOT NULL,
        [Name] nvarchar(100) NOT NULL,
        [Description] nvarchar(256) NULL,
        [CreatedAt] datetimeoffset NOT NULL,
        [UpdatedAt] datetimeoffset NULL,
        CONSTRAINT [PK_Roles] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261003140708_InitialCreate'
)
BEGIN
    CREATE TABLE [ServiceCategories] (
        [Id] uniqueidentifier NOT NULL,
        [Name] nvarchar(100) NOT NULL,
        [Description] nvarchar(500) NULL,
        [SortOrder] int NOT NULL,
        [IsActive] bit NOT NULL,
        [CreatedAt] datetimeoffset NOT NULL,
        [UpdatedAt] datetimeoffset NULL,
        CONSTRAINT [PK_ServiceCategories] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261003140708_InitialCreate'
)
BEGIN
    CREATE TABLE [Users] (
        [Id] uniqueidentifier NOT NULL,
        [Email] nvarchar(256) NOT NULL,
        [PhoneNumber] nvarchar(30) NULL,
        [FirstName] nvarchar(100) NOT NULL,
        [LastName] nvarchar(100) NOT NULL,
        [PasswordHash] nvarchar(500) NULL,
        [IsActive] bit NOT NULL,
        [LastLoginAt] datetimeoffset NULL,
        [CreatedAt] datetimeoffset NOT NULL,
        [UpdatedAt] datetimeoffset NULL,
        CONSTRAINT [PK_Users] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261003140708_InitialCreate'
)
BEGIN
    CREATE TABLE [Services] (
        [Id] uniqueidentifier NOT NULL,
        [ServiceCategoryId] uniqueidentifier NULL,
        [Name] nvarchar(150) NOT NULL,
        [Description] nvarchar(1000) NULL,
        [DurationMinutes] int NOT NULL,
        [Price] decimal(18,2) NOT NULL,
        [IsActive] bit NOT NULL,
        [IsOnlineBookable] bit NOT NULL,
        [SortOrder] int NOT NULL,
        [CreatedAt] datetimeoffset NOT NULL,
        [UpdatedAt] datetimeoffset NULL,
        CONSTRAINT [PK_Services] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_Services_ServiceCategories_ServiceCategoryId] FOREIGN KEY ([ServiceCategoryId]) REFERENCES [ServiceCategories] ([Id]) ON DELETE SET NULL
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261003140708_InitialCreate'
)
BEGIN
    CREATE TABLE [Customers] (
        [Id] uniqueidentifier NOT NULL,
        [FirstName] nvarchar(100) NOT NULL,
        [LastName] nvarchar(100) NOT NULL,
        [Email] nvarchar(256) NULL,
        [PhoneNumber] nvarchar(30) NULL,
        [DateOfBirth] date NULL,
        [Gender] nvarchar(20) NULL,
        [Address] nvarchar(500) NULL,
        [IsWalkIn] bit NOT NULL,
        [MarketingConsent] bit NOT NULL,
        [UserId] uniqueidentifier NULL,
        [CreatedAt] datetimeoffset NOT NULL,
        [UpdatedAt] datetimeoffset NULL,
        CONSTRAINT [PK_Customers] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_Customers_Users_UserId] FOREIGN KEY ([UserId]) REFERENCES [Users] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261003140708_InitialCreate'
)
BEGIN
    CREATE TABLE [Staff] (
        [Id] uniqueidentifier NOT NULL,
        [FirstName] nvarchar(100) NOT NULL,
        [LastName] nvarchar(100) NOT NULL,
        [Email] nvarchar(256) NULL,
        [PhoneNumber] nvarchar(30) NULL,
        [JobTitle] nvarchar(100) NULL,
        [CalendarColor] nvarchar(9) NULL,
        [IsActive] bit NOT NULL,
        [SortOrder] int NOT NULL,
        [UserId] uniqueidentifier NULL,
        [CreatedAt] datetimeoffset NOT NULL,
        [UpdatedAt] datetimeoffset NULL,
        CONSTRAINT [PK_Staff] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_Staff_Users_UserId] FOREIGN KEY ([UserId]) REFERENCES [Users] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261003140708_InitialCreate'
)
BEGIN
    CREATE TABLE [UserRoles] (
        [Id] uniqueidentifier NOT NULL,
        [UserId] uniqueidentifier NOT NULL,
        [RoleId] uniqueidentifier NOT NULL,
        [AssignedAt] datetimeoffset NOT NULL,
        CONSTRAINT [PK_UserRoles] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_UserRoles_Roles_RoleId] FOREIGN KEY ([RoleId]) REFERENCES [Roles] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_UserRoles_Users_UserId] FOREIGN KEY ([UserId]) REFERENCES [Users] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261003140708_InitialCreate'
)
BEGIN
    CREATE TABLE [Appointments] (
        [Id] uniqueidentifier NOT NULL,
        [CustomerId] uniqueidentifier NULL,
        [WalkInCustomerName] nvarchar(200) NULL,
        [WalkInCustomerPhone] nvarchar(30) NULL,
        [StartsAt] datetimeoffset NOT NULL,
        [EndsAt] datetimeoffset NOT NULL,
        [Status] nvarchar(20) NOT NULL,
        [Source] nvarchar(20) NOT NULL,
        [Notes] nvarchar(2000) NULL,
        [CancellationReason] nvarchar(500) NULL,
        [RecurringSeriesId] uniqueidentifier NULL,
        [CreatedByUserId] uniqueidentifier NULL,
        [DeletedAt] datetimeoffset NULL,
        [CreatedAt] datetimeoffset NOT NULL,
        [UpdatedAt] datetimeoffset NULL,
        CONSTRAINT [PK_Appointments] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_Appointments_Appointments_RecurringSeriesId] FOREIGN KEY ([RecurringSeriesId]) REFERENCES [Appointments] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_Appointments_Customers_CustomerId] FOREIGN KEY ([CustomerId]) REFERENCES [Customers] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_Appointments_Users_CreatedByUserId] FOREIGN KEY ([CreatedByUserId]) REFERENCES [Users] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261003140708_InitialCreate'
)
BEGIN
    CREATE TABLE [CustomerNotes] (
        [Id] uniqueidentifier NOT NULL,
        [CustomerId] uniqueidentifier NOT NULL,
        [Note] nvarchar(2000) NOT NULL,
        [CreatedByUserId] uniqueidentifier NULL,
        [CreatedAt] datetimeoffset NOT NULL,
        [UpdatedAt] datetimeoffset NULL,
        CONSTRAINT [PK_CustomerNotes] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_CustomerNotes_Customers_CustomerId] FOREIGN KEY ([CustomerId]) REFERENCES [Customers] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_CustomerNotes_Users_CreatedByUserId] FOREIGN KEY ([CreatedByUserId]) REFERENCES [Users] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261003140708_InitialCreate'
)
BEGIN
    CREATE TABLE [BlockedTime] (
        [Id] uniqueidentifier NOT NULL,
        [StaffId] uniqueidentifier NULL,
        [StartsAt] datetimeoffset NOT NULL,
        [EndsAt] datetimeoffset NOT NULL,
        [Type] nvarchar(20) NOT NULL,
        [Reason] nvarchar(500) NULL,
        [CreatedByUserId] uniqueidentifier NULL,
        [CreatedAt] datetimeoffset NOT NULL,
        [UpdatedAt] datetimeoffset NULL,
        CONSTRAINT [PK_BlockedTime] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_BlockedTime_Staff_StaffId] FOREIGN KEY ([StaffId]) REFERENCES [Staff] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_BlockedTime_Users_CreatedByUserId] FOREIGN KEY ([CreatedByUserId]) REFERENCES [Users] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261003140708_InitialCreate'
)
BEGIN
    CREATE TABLE [StaffServices] (
        [Id] uniqueidentifier NOT NULL,
        [StaffId] uniqueidentifier NOT NULL,
        [ServiceId] uniqueidentifier NOT NULL,
        [CreatedAt] datetimeoffset NOT NULL,
        [UpdatedAt] datetimeoffset NULL,
        CONSTRAINT [PK_StaffServices] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_StaffServices_Services_ServiceId] FOREIGN KEY ([ServiceId]) REFERENCES [Services] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_StaffServices_Staff_StaffId] FOREIGN KEY ([StaffId]) REFERENCES [Staff] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261003140708_InitialCreate'
)
BEGIN
    CREATE TABLE [StaffTimeOff] (
        [Id] uniqueidentifier NOT NULL,
        [StaffId] uniqueidentifier NOT NULL,
        [StartsAt] datetimeoffset NOT NULL,
        [EndsAt] datetimeoffset NOT NULL,
        [Type] nvarchar(20) NOT NULL,
        [Reason] nvarchar(500) NULL,
        [CreatedAt] datetimeoffset NOT NULL,
        [UpdatedAt] datetimeoffset NULL,
        CONSTRAINT [PK_StaffTimeOff] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_StaffTimeOff_Staff_StaffId] FOREIGN KEY ([StaffId]) REFERENCES [Staff] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261003140708_InitialCreate'
)
BEGIN
    CREATE TABLE [StaffWorkingHours] (
        [Id] uniqueidentifier NOT NULL,
        [StaffId] uniqueidentifier NOT NULL,
        [DayOfWeek] nvarchar(20) NOT NULL,
        [StartTime] time NOT NULL,
        [EndTime] time NOT NULL,
        [IsWorkingDay] bit NOT NULL,
        [CreatedAt] datetimeoffset NOT NULL,
        [UpdatedAt] datetimeoffset NULL,
        CONSTRAINT [PK_StaffWorkingHours] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_StaffWorkingHours_Staff_StaffId] FOREIGN KEY ([StaffId]) REFERENCES [Staff] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261003140708_InitialCreate'
)
BEGIN
    CREATE TABLE [AppointmentServices] (
        [Id] uniqueidentifier NOT NULL,
        [AppointmentId] uniqueidentifier NOT NULL,
        [ServiceId] uniqueidentifier NOT NULL,
        [StaffId] uniqueidentifier NULL,
        [ServiceNameSnapshot] nvarchar(150) NOT NULL,
        [DurationMinutes] int NOT NULL,
        [UnitPrice] decimal(18,2) NOT NULL,
        [SortOrder] int NOT NULL,
        [Notes] nvarchar(2000) NULL,
        [CreatedAt] datetimeoffset NOT NULL,
        [UpdatedAt] datetimeoffset NULL,
        CONSTRAINT [PK_AppointmentServices] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_AppointmentServices_Appointments_AppointmentId] FOREIGN KEY ([AppointmentId]) REFERENCES [Appointments] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_AppointmentServices_Services_ServiceId] FOREIGN KEY ([ServiceId]) REFERENCES [Services] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_AppointmentServices_Staff_StaffId] FOREIGN KEY ([StaffId]) REFERENCES [Staff] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261003140708_InitialCreate'
)
BEGIN
    CREATE TABLE [AppointmentStatusHistory] (
        [Id] uniqueidentifier NOT NULL,
        [AppointmentId] uniqueidentifier NOT NULL,
        [FromStatus] nvarchar(20) NULL,
        [ToStatus] nvarchar(20) NOT NULL,
        [Reason] nvarchar(500) NULL,
        [ChangedByUserId] uniqueidentifier NULL,
        [ChangedAt] datetimeoffset NOT NULL,
        CONSTRAINT [PK_AppointmentStatusHistory] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_AppointmentStatusHistory_Appointments_AppointmentId] FOREIGN KEY ([AppointmentId]) REFERENCES [Appointments] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_AppointmentStatusHistory_Users_ChangedByUserId] FOREIGN KEY ([ChangedByUserId]) REFERENCES [Users] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261003140708_InitialCreate'
)
BEGIN
    CREATE TABLE [Invoices] (
        [Id] uniqueidentifier NOT NULL,
        [InvoiceNumber] nvarchar(50) NOT NULL,
        [AppointmentId] uniqueidentifier NULL,
        [CustomerId] uniqueidentifier NULL,
        [Status] nvarchar(20) NOT NULL,
        [Currency] nvarchar(3) NOT NULL,
        [SubTotal] decimal(18,2) NOT NULL,
        [DiscountTotal] decimal(18,2) NOT NULL,
        [TaxTotal] decimal(18,2) NOT NULL,
        [TotalAmount] decimal(18,2) NOT NULL,
        [IssuedAt] datetimeoffset NULL,
        [DueAt] datetimeoffset NULL,
        [Notes] nvarchar(2000) NULL,
        [CreatedByUserId] uniqueidentifier NULL,
        [DeletedAt] datetimeoffset NULL,
        [CreatedAt] datetimeoffset NOT NULL,
        [UpdatedAt] datetimeoffset NULL,
        CONSTRAINT [PK_Invoices] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_Invoices_Appointments_AppointmentId] FOREIGN KEY ([AppointmentId]) REFERENCES [Appointments] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_Invoices_Customers_CustomerId] FOREIGN KEY ([CustomerId]) REFERENCES [Customers] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_Invoices_Users_CreatedByUserId] FOREIGN KEY ([CreatedByUserId]) REFERENCES [Users] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261003140708_InitialCreate'
)
BEGIN
    CREATE TABLE [InvoiceItems] (
        [Id] uniqueidentifier NOT NULL,
        [InvoiceId] uniqueidentifier NOT NULL,
        [AppointmentServiceId] uniqueidentifier NULL,
        [ServiceId] uniqueidentifier NULL,
        [ItemType] nvarchar(20) NOT NULL,
        [Description] nvarchar(500) NOT NULL,
        [Quantity] decimal(18,3) NOT NULL,
        [UnitPrice] decimal(18,2) NOT NULL,
        [DiscountAmount] decimal(18,2) NOT NULL,
        [TaxAmount] decimal(18,2) NOT NULL,
        [LineTotal] decimal(18,2) NOT NULL,
        [SortOrder] int NOT NULL,
        [CreatedAt] datetimeoffset NOT NULL,
        [UpdatedAt] datetimeoffset NULL,
        CONSTRAINT [PK_InvoiceItems] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_InvoiceItems_AppointmentServices_AppointmentServiceId] FOREIGN KEY ([AppointmentServiceId]) REFERENCES [AppointmentServices] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_InvoiceItems_Invoices_InvoiceId] FOREIGN KEY ([InvoiceId]) REFERENCES [Invoices] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_InvoiceItems_Services_ServiceId] FOREIGN KEY ([ServiceId]) REFERENCES [Services] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261003140708_InitialCreate'
)
BEGIN
    CREATE TABLE [Payments] (
        [Id] uniqueidentifier NOT NULL,
        [InvoiceId] uniqueidentifier NOT NULL,
        [Amount] decimal(18,2) NOT NULL,
        [Currency] nvarchar(3) NOT NULL,
        [Method] nvarchar(20) NOT NULL,
        [Status] nvarchar(20) NOT NULL,
        [Reference] nvarchar(100) NULL,
        [PaidAt] datetimeoffset NOT NULL,
        [RefundOfPaymentId] uniqueidentifier NULL,
        [ReceivedByUserId] uniqueidentifier NULL,
        [Notes] nvarchar(2000) NULL,
        [DeletedAt] datetimeoffset NULL,
        [CreatedAt] datetimeoffset NOT NULL,
        [UpdatedAt] datetimeoffset NULL,
        CONSTRAINT [PK_Payments] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_Payments_Invoices_InvoiceId] FOREIGN KEY ([InvoiceId]) REFERENCES [Invoices] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_Payments_Payments_RefundOfPaymentId] FOREIGN KEY ([RefundOfPaymentId]) REFERENCES [Payments] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_Payments_Users_ReceivedByUserId] FOREIGN KEY ([ReceivedByUserId]) REFERENCES [Users] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261003140708_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Appointments_CreatedByUserId] ON [Appointments] ([CreatedByUserId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261003140708_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Appointments_CustomerId_StartsAt] ON [Appointments] ([CustomerId], [StartsAt]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261003140708_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Appointments_RecurringSeriesId] ON [Appointments] ([RecurringSeriesId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261003140708_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Appointments_StartsAt_EndsAt] ON [Appointments] ([StartsAt], [EndsAt]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261003140708_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Appointments_Status] ON [Appointments] ([Status]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261003140708_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_AppointmentServices_AppointmentId_SortOrder] ON [AppointmentServices] ([AppointmentId], [SortOrder]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261003140708_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_AppointmentServices_ServiceId] ON [AppointmentServices] ([ServiceId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261003140708_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_AppointmentServices_StaffId_AppointmentId] ON [AppointmentServices] ([StaffId], [AppointmentId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261003140708_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_AppointmentStatusHistory_AppointmentId_ChangedAt] ON [AppointmentStatusHistory] ([AppointmentId], [ChangedAt]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261003140708_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_AppointmentStatusHistory_ChangedByUserId] ON [AppointmentStatusHistory] ([ChangedByUserId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261003140708_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_BlockedTime_CreatedByUserId] ON [BlockedTime] ([CreatedByUserId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261003140708_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_BlockedTime_StaffId_StartsAt_EndsAt] ON [BlockedTime] ([StaffId], [StartsAt], [EndsAt]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261003140708_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_BlockedTime_StartsAt_EndsAt] ON [BlockedTime] ([StartsAt], [EndsAt]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261003140708_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_CustomerNotes_CreatedByUserId] ON [CustomerNotes] ([CreatedByUserId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261003140708_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_CustomerNotes_CustomerId] ON [CustomerNotes] ([CustomerId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261003140708_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Customers_Email] ON [Customers] ([Email]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261003140708_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Customers_LastName_FirstName] ON [Customers] ([LastName], [FirstName]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261003140708_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Customers_PhoneNumber] ON [Customers] ([PhoneNumber]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261003140708_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Customers_UserId] ON [Customers] ([UserId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261003140708_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_InvoiceItems_AppointmentServiceId] ON [InvoiceItems] ([AppointmentServiceId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261003140708_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_InvoiceItems_InvoiceId_SortOrder] ON [InvoiceItems] ([InvoiceId], [SortOrder]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261003140708_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_InvoiceItems_ServiceId] ON [InvoiceItems] ([ServiceId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261003140708_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Invoices_AppointmentId] ON [Invoices] ([AppointmentId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261003140708_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Invoices_CreatedByUserId] ON [Invoices] ([CreatedByUserId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261003140708_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Invoices_CustomerId] ON [Invoices] ([CustomerId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261003140708_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Invoices_InvoiceNumber] ON [Invoices] ([InvoiceNumber]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261003140708_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Invoices_Status] ON [Invoices] ([Status]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261003140708_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Payments_InvoiceId] ON [Payments] ([InvoiceId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261003140708_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Payments_PaidAt] ON [Payments] ([PaidAt]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261003140708_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Payments_ReceivedByUserId] ON [Payments] ([ReceivedByUserId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261003140708_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Payments_RefundOfPaymentId] ON [Payments] ([RefundOfPaymentId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261003140708_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Roles_Name] ON [Roles] ([Name]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261003140708_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_ServiceCategories_Name] ON [ServiceCategories] ([Name]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261003140708_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Services_IsActive_IsOnlineBookable] ON [Services] ([IsActive], [IsOnlineBookable]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261003140708_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Services_ServiceCategoryId] ON [Services] ([ServiceCategoryId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261003140708_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Staff_IsActive] ON [Staff] ([IsActive]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261003140708_InitialCreate'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_Staff_UserId] ON [Staff] ([UserId]) WHERE [UserId] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261003140708_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_StaffServices_ServiceId] ON [StaffServices] ([ServiceId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261003140708_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_StaffServices_StaffId_ServiceId] ON [StaffServices] ([StaffId], [ServiceId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261003140708_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_StaffTimeOff_StaffId_StartsAt_EndsAt] ON [StaffTimeOff] ([StaffId], [StartsAt], [EndsAt]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261003140708_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_StaffWorkingHours_StaffId_DayOfWeek_StartTime] ON [StaffWorkingHours] ([StaffId], [DayOfWeek], [StartTime]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261003140708_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_UserRoles_RoleId] ON [UserRoles] ([RoleId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261003140708_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_UserRoles_UserId_RoleId] ON [UserRoles] ([UserId], [RoleId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261003140708_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Users_Email] ON [Users] ([Email]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261003140708_InitialCreate'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261003140708_InitialCreate', N'10.0.12');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261003203643_AddCustomerIsActive'
)
BEGIN
    ALTER TABLE [Customers] ADD [IsActive] bit NOT NULL DEFAULT CAST(1 AS bit);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261003203643_AddCustomerIsActive'
)
BEGIN
    CREATE INDEX [IX_Customers_IsActive] ON [Customers] ([IsActive]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261003203643_AddCustomerIsActive'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261003203643_AddCustomerIsActive', N'10.0.12');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261004111115_AddCouponsAndInvoiceDiscounts'
)
BEGIN
    ALTER TABLE [Invoices] ADD [CouponCode] nvarchar(50) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261004111115_AddCouponsAndInvoiceDiscounts'
)
BEGIN
    ALTER TABLE [Invoices] ADD [CouponDiscount] decimal(18,2) NOT NULL DEFAULT 0.0;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261004111115_AddCouponsAndInvoiceDiscounts'
)
BEGIN
    ALTER TABLE [Invoices] ADD [CouponId] uniqueidentifier NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261004111115_AddCouponsAndInvoiceDiscounts'
)
BEGIN
    ALTER TABLE [Invoices] ADD [ManualDiscount] decimal(18,2) NOT NULL DEFAULT 0.0;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261004111115_AddCouponsAndInvoiceDiscounts'
)
BEGIN
    CREATE TABLE [Coupons] (
        [Id] uniqueidentifier NOT NULL,
        [Code] nvarchar(50) NOT NULL,
        [DiscountType] nvarchar(20) NOT NULL,
        [DiscountValue] decimal(18,2) NOT NULL,
        [IsActive] bit NOT NULL,
        [ValidFrom] date NULL,
        [ValidUntil] date NULL,
        [CreatedAt] datetimeoffset NOT NULL,
        [UpdatedAt] datetimeoffset NULL,
        CONSTRAINT [PK_Coupons] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261004111115_AddCouponsAndInvoiceDiscounts'
)
BEGIN
    CREATE INDEX [IX_Invoices_CouponId] ON [Invoices] ([CouponId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261004111115_AddCouponsAndInvoiceDiscounts'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Coupons_Code] ON [Coupons] ([Code]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261004111115_AddCouponsAndInvoiceDiscounts'
)
BEGIN
    CREATE INDEX [IX_Coupons_IsActive] ON [Coupons] ([IsActive]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261004111115_AddCouponsAndInvoiceDiscounts'
)
BEGIN
    ALTER TABLE [Invoices] ADD CONSTRAINT [FK_Invoices_Coupons_CouponId] FOREIGN KEY ([CouponId]) REFERENCES [Coupons] ([Id]) ON DELETE NO ACTION;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261004111115_AddCouponsAndInvoiceDiscounts'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261004111115_AddCouponsAndInvoiceDiscounts', N'10.0.12');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261004175803_AddServiceBundles'
)
BEGIN
    ALTER TABLE [Invoices] ADD [BundleDiscount] decimal(18,2) NOT NULL DEFAULT 0.0;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261004175803_AddServiceBundles'
)
BEGIN
    ALTER TABLE [Invoices] ADD [BundleNameSnapshot] nvarchar(150) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261004175803_AddServiceBundles'
)
BEGIN
    ALTER TABLE [Invoices] ADD [ServiceBundleId] uniqueidentifier NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261004175803_AddServiceBundles'
)
BEGIN
    ALTER TABLE [Appointments] ADD [BundlePriceSnapshot] decimal(18,2) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261004175803_AddServiceBundles'
)
BEGIN
    ALTER TABLE [Appointments] ADD [ServiceBundleId] uniqueidentifier NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261004175803_AddServiceBundles'
)
BEGIN
    CREATE TABLE [ServiceBundles] (
        [Id] uniqueidentifier NOT NULL,
        [ServiceCategoryId] uniqueidentifier NULL,
        [Name] nvarchar(150) NOT NULL,
        [Description] nvarchar(1000) NULL,
        [Price] decimal(18,2) NOT NULL,
        [IsActive] bit NOT NULL,
        [SortOrder] int NOT NULL,
        [CreatedAt] datetimeoffset NOT NULL,
        [UpdatedAt] datetimeoffset NULL,
        CONSTRAINT [PK_ServiceBundles] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_ServiceBundles_ServiceCategories_ServiceCategoryId] FOREIGN KEY ([ServiceCategoryId]) REFERENCES [ServiceCategories] ([Id]) ON DELETE SET NULL
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261004175803_AddServiceBundles'
)
BEGIN
    CREATE TABLE [ServiceBundleItems] (
        [Id] uniqueidentifier NOT NULL,
        [ServiceBundleId] uniqueidentifier NOT NULL,
        [ServiceId] uniqueidentifier NOT NULL,
        [DisplayOrder] int NOT NULL,
        [Quantity] int NOT NULL,
        [CreatedAt] datetimeoffset NOT NULL,
        [UpdatedAt] datetimeoffset NULL,
        CONSTRAINT [PK_ServiceBundleItems] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_ServiceBundleItems_ServiceBundles_ServiceBundleId] FOREIGN KEY ([ServiceBundleId]) REFERENCES [ServiceBundles] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_ServiceBundleItems_Services_ServiceId] FOREIGN KEY ([ServiceId]) REFERENCES [Services] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261004175803_AddServiceBundles'
)
BEGIN
    CREATE INDEX [IX_Invoices_ServiceBundleId] ON [Invoices] ([ServiceBundleId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261004175803_AddServiceBundles'
)
BEGIN
    CREATE INDEX [IX_Appointments_ServiceBundleId] ON [Appointments] ([ServiceBundleId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261004175803_AddServiceBundles'
)
BEGIN
    CREATE UNIQUE INDEX [IX_ServiceBundleItems_ServiceBundleId_ServiceId] ON [ServiceBundleItems] ([ServiceBundleId], [ServiceId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261004175803_AddServiceBundles'
)
BEGIN
    CREATE INDEX [IX_ServiceBundleItems_ServiceId] ON [ServiceBundleItems] ([ServiceId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261004175803_AddServiceBundles'
)
BEGIN
    CREATE INDEX [IX_ServiceBundles_IsActive_ServiceCategoryId] ON [ServiceBundles] ([IsActive], [ServiceCategoryId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261004175803_AddServiceBundles'
)
BEGIN
    CREATE INDEX [IX_ServiceBundles_ServiceCategoryId] ON [ServiceBundles] ([ServiceCategoryId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261004175803_AddServiceBundles'
)
BEGIN
    ALTER TABLE [Appointments] ADD CONSTRAINT [FK_Appointments_ServiceBundles_ServiceBundleId] FOREIGN KEY ([ServiceBundleId]) REFERENCES [ServiceBundles] ([Id]) ON DELETE NO ACTION;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261004175803_AddServiceBundles'
)
BEGIN
    ALTER TABLE [Invoices] ADD CONSTRAINT [FK_Invoices_ServiceBundles_ServiceBundleId] FOREIGN KEY ([ServiceBundleId]) REFERENCES [ServiceBundles] ([Id]) ON DELETE NO ACTION;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261004175803_AddServiceBundles'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261004175803_AddServiceBundles', N'10.0.12');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261005110301_AddAppointmentReminders'
)
BEGIN
    ALTER TABLE [Customers] ADD [WhatsAppOptInDate] datetimeoffset NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261005110301_AddAppointmentReminders'
)
BEGIN
    ALTER TABLE [Customers] ADD [WhatsAppOptInSource] nvarchar(40) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261005110301_AddAppointmentReminders'
)
BEGIN
    ALTER TABLE [Customers] ADD [WhatsAppOptInStatus] nvarchar(20) NOT NULL DEFAULT N'Unknown';
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261005110301_AddAppointmentReminders'
)
BEGIN
    ALTER TABLE [Customers] ADD [WhatsAppOptOutDate] datetimeoffset NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261005110301_AddAppointmentReminders'
)
BEGIN
    CREATE TABLE [AppointmentReminders] (
        [Id] uniqueidentifier NOT NULL,
        [AppointmentId] uniqueidentifier NOT NULL,
        [CustomerId] uniqueidentifier NOT NULL,
        [ReminderType] nvarchar(20) NOT NULL,
        [Status] nvarchar(20) NOT NULL,
        [Channel] nvarchar(20) NOT NULL,
        [ScheduledAt] datetimeoffset NOT NULL,
        [SentAt] datetimeoffset NULL,
        [AttemptCount] int NOT NULL,
        [LastAttemptAt] datetimeoffset NULL,
        [ProviderMessageId] nvarchar(64) NULL,
        [FailureReason] nvarchar(500) NULL,
        [NextAttemptAt] datetimeoffset NULL,
        [ClaimedBy] nvarchar(100) NULL,
        [ClaimedAt] datetimeoffset NULL,
        [CreatedAt] datetimeoffset NOT NULL,
        [UpdatedAt] datetimeoffset NULL,
        CONSTRAINT [PK_AppointmentReminders] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_AppointmentReminders_Appointments_AppointmentId] FOREIGN KEY ([AppointmentId]) REFERENCES [Appointments] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_AppointmentReminders_Customers_CustomerId] FOREIGN KEY ([CustomerId]) REFERENCES [Customers] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261005110301_AddAppointmentReminders'
)
BEGIN
    CREATE TABLE [ReminderRules] (
        [Id] uniqueidentifier NOT NULL,
        [ReminderType] nvarchar(20) NOT NULL,
        [OffsetMinutes] int NOT NULL,
        [IsEnabled] bit NOT NULL,
        [CreatedAt] datetimeoffset NOT NULL,
        [UpdatedAt] datetimeoffset NULL,
        CONSTRAINT [PK_ReminderRules] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261005110301_AddAppointmentReminders'
)
BEGIN
    IF EXISTS (SELECT * FROM [sys].[identity_columns] WHERE [name] IN (N'Id', N'CreatedAt', N'IsEnabled', N'OffsetMinutes', N'ReminderType', N'UpdatedAt') AND [object_id] = OBJECT_ID(N'[ReminderRules]'))
        SET IDENTITY_INSERT [ReminderRules] ON;
    EXEC(N'INSERT INTO [ReminderRules] ([Id], [CreatedAt], [IsEnabled], [OffsetMinutes], [ReminderType], [UpdatedAt])
    VALUES (''5eed0000-0000-4000-8000-000000000001'', ''2026-10-05T00:00:00.0000000+00:00'', CAST(1 AS bit), 0, N''Confirmation'', NULL),
    (''5eed0000-0000-4000-8000-000000000002'', ''2026-10-05T00:00:00.0000000+00:00'', CAST(1 AS bit), 1440, N''Reminder'', NULL),
    (''5eed0000-0000-4000-8000-000000000003'', ''2026-10-05T00:00:00.0000000+00:00'', CAST(1 AS bit), 120, N''Reminder'', NULL),
    (''5eed0000-0000-4000-8000-000000000004'', ''2026-10-05T00:00:00.0000000+00:00'', CAST(1 AS bit), 0, N''Cancellation'', NULL),
    (''5eed0000-0000-4000-8000-000000000005'', ''2026-10-05T00:00:00.0000000+00:00'', CAST(1 AS bit), 0, N''Rescheduled'', NULL)');
    IF EXISTS (SELECT * FROM [sys].[identity_columns] WHERE [name] IN (N'Id', N'CreatedAt', N'IsEnabled', N'OffsetMinutes', N'ReminderType', N'UpdatedAt') AND [object_id] = OBJECT_ID(N'[ReminderRules]'))
        SET IDENTITY_INSERT [ReminderRules] OFF;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261005110301_AddAppointmentReminders'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_AppointmentReminders_AppointmentId_ReminderType_ScheduledAt] ON [AppointmentReminders] ([AppointmentId], [ReminderType], [ScheduledAt]) WHERE [Status] = ''Pending''');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261005110301_AddAppointmentReminders'
)
BEGIN
    CREATE INDEX [IX_AppointmentReminders_CustomerId] ON [AppointmentReminders] ([CustomerId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261005110301_AddAppointmentReminders'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_AppointmentReminders_ProviderMessageId] ON [AppointmentReminders] ([ProviderMessageId]) WHERE [ProviderMessageId] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261005110301_AddAppointmentReminders'
)
BEGIN
    CREATE INDEX [IX_AppointmentReminders_Status_ScheduledAt] ON [AppointmentReminders] ([Status], [ScheduledAt]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261005110301_AddAppointmentReminders'
)
BEGIN
    CREATE UNIQUE INDEX [IX_ReminderRules_ReminderType_OffsetMinutes] ON [ReminderRules] ([ReminderType], [OffsetMinutes]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261005110301_AddAppointmentReminders'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261005110301_AddAppointmentReminders', N'10.0.12');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261005164948_AddStaffAttendance'
)
BEGIN
    CREATE TABLE [StaffAttendance] (
        [Id] uniqueidentifier NOT NULL,
        [StaffId] uniqueidentifier NOT NULL,
        [WorkDate] date NOT NULL,
        [CheckInAt] datetimeoffset NOT NULL,
        [CheckOutAt] datetimeoffset NULL,
        [Status] nvarchar(20) NOT NULL,
        [CreatedAt] datetimeoffset NOT NULL,
        [UpdatedAt] datetimeoffset NULL,
        CONSTRAINT [PK_StaffAttendance] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_StaffAttendance_Staff_StaffId] FOREIGN KEY ([StaffId]) REFERENCES [Staff] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261005164948_AddStaffAttendance'
)
BEGIN
    CREATE UNIQUE INDEX [IX_StaffAttendance_StaffId_WorkDate] ON [StaffAttendance] ([StaffId], [WorkDate]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261005164948_AddStaffAttendance'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261005164948_AddStaffAttendance', N'10.0.12');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261010164338_AddInventory'
)
BEGIN
    ALTER TABLE [InvoiceItems] ADD [ProductId] uniqueidentifier NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261010164338_AddInventory'
)
BEGIN
    CREATE TABLE [InventoryProducts] (
        [Id] uniqueidentifier NOT NULL,
        [Name] nvarchar(200) NOT NULL,
        [Brand] nvarchar(100) NULL,
        [Sku] nvarchar(50) NOT NULL,
        [Category] nvarchar(100) NULL,
        [InventoryType] nvarchar(20) NOT NULL,
        [UnitOfMeasure] nvarchar(20) NOT NULL,
        [CostPrice] decimal(18,2) NULL,
        [SellingPrice] decimal(18,2) NULL,
        [CurrentStock] decimal(18,3) NOT NULL,
        [MinimumStock] decimal(18,3) NOT NULL,
        [IsActive] bit NOT NULL,
        [StockVersion] uniqueidentifier NOT NULL,
        [CreatedAt] datetimeoffset NOT NULL,
        [UpdatedAt] datetimeoffset NULL,
        CONSTRAINT [PK_InventoryProducts] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261010164338_AddInventory'
)
BEGIN
    CREATE TABLE [StockMovements] (
        [Id] uniqueidentifier NOT NULL,
        [ProductId] uniqueidentifier NOT NULL,
        [MovementType] nvarchar(20) NOT NULL,
        [QuantityChange] decimal(18,3) NOT NULL,
        [StockBefore] decimal(18,3) NOT NULL,
        [StockAfter] decimal(18,3) NOT NULL,
        [OccurredAt] datetimeoffset NOT NULL,
        [Reference] nvarchar(100) NULL,
        [Notes] nvarchar(500) NULL,
        [InvoiceId] uniqueidentifier NULL,
        [PerformedByUserId] uniqueidentifier NULL,
        [ReversalOfMovementId] uniqueidentifier NULL,
        [CreatedAt] datetimeoffset NOT NULL,
        [UpdatedAt] datetimeoffset NULL,
        CONSTRAINT [PK_StockMovements] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_StockMovements_InventoryProducts_ProductId] FOREIGN KEY ([ProductId]) REFERENCES [InventoryProducts] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_StockMovements_Invoices_InvoiceId] FOREIGN KEY ([InvoiceId]) REFERENCES [Invoices] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_StockMovements_StockMovements_ReversalOfMovementId] FOREIGN KEY ([ReversalOfMovementId]) REFERENCES [StockMovements] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_StockMovements_Users_PerformedByUserId] FOREIGN KEY ([PerformedByUserId]) REFERENCES [Users] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261010164338_AddInventory'
)
BEGIN
    CREATE INDEX [IX_InvoiceItems_ProductId] ON [InvoiceItems] ([ProductId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261010164338_AddInventory'
)
BEGIN
    CREATE INDEX [IX_InventoryProducts_InventoryType] ON [InventoryProducts] ([InventoryType]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261010164338_AddInventory'
)
BEGIN
    CREATE INDEX [IX_InventoryProducts_IsActive] ON [InventoryProducts] ([IsActive]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261010164338_AddInventory'
)
BEGIN
    CREATE UNIQUE INDEX [IX_InventoryProducts_Sku] ON [InventoryProducts] ([Sku]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261010164338_AddInventory'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_StockMovements_InvoiceId_ProductId_MovementType] ON [StockMovements] ([InvoiceId], [ProductId], [MovementType]) WHERE [InvoiceId] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261010164338_AddInventory'
)
BEGIN
    CREATE INDEX [IX_StockMovements_PerformedByUserId] ON [StockMovements] ([PerformedByUserId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261010164338_AddInventory'
)
BEGIN
    CREATE INDEX [IX_StockMovements_ProductId_OccurredAt] ON [StockMovements] ([ProductId], [OccurredAt]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261010164338_AddInventory'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_StockMovements_ReversalOfMovementId] ON [StockMovements] ([ReversalOfMovementId]) WHERE [ReversalOfMovementId] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261010164338_AddInventory'
)
BEGIN
    ALTER TABLE [InvoiceItems] ADD CONSTRAINT [FK_InvoiceItems_InventoryProducts_ProductId] FOREIGN KEY ([ProductId]) REFERENCES [InventoryProducts] ([Id]) ON DELETE NO ACTION;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261010164338_AddInventory'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261010164338_AddInventory', N'10.0.12');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261010195040_AddVatAndTips'
)
BEGIN
    ALTER TABLE [Invoices] ADD [PricesIncludeTax] bit NOT NULL DEFAULT CAST(0 AS bit);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261010195040_AddVatAndTips'
)
BEGIN
    ALTER TABLE [Invoices] ADD [TaxRate] decimal(5,2) NOT NULL DEFAULT 0.0;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261010195040_AddVatAndTips'
)
BEGIN
    ALTER TABLE [Invoices] ADD [TipAmount] decimal(18,2) NOT NULL DEFAULT 0.0;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261010195040_AddVatAndTips'
)
BEGIN
    ALTER TABLE [Invoices] ADD [TipPercentage] decimal(5,2) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261010195040_AddVatAndTips'
)
BEGIN
    ALTER TABLE [Invoices] ADD [TipStaffId] uniqueidentifier NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261010195040_AddVatAndTips'
)
BEGIN
    CREATE TABLE [SalonSettings] (
        [Id] uniqueidentifier NOT NULL,
        [TaxRate] decimal(5,2) NOT NULL,
        [PricesIncludeTax] bit NOT NULL,
        [CreatedAt] datetimeoffset NOT NULL,
        [UpdatedAt] datetimeoffset NULL,
        CONSTRAINT [PK_SalonSettings] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261010195040_AddVatAndTips'
)
BEGIN
    IF EXISTS (SELECT * FROM [sys].[identity_columns] WHERE [name] IN (N'Id', N'TaxRate', N'PricesIncludeTax', N'CreatedAt', N'UpdatedAt') AND [object_id] = OBJECT_ID(N'[SalonSettings]'))
        SET IDENTITY_INSERT [SalonSettings] ON;
    EXEC(N'INSERT INTO [SalonSettings] ([Id], [TaxRate], [PricesIncludeTax], [CreatedAt], [UpdatedAt])
    VALUES (''6d2f8b41-9c57-4e3a-b8d4-1f0a7e5c9b26'', 5.0, CAST(0 AS bit), ''2026-10-10T00:00:00.0000000+00:00'', NULL)');
    IF EXISTS (SELECT * FROM [sys].[identity_columns] WHERE [name] IN (N'Id', N'TaxRate', N'PricesIncludeTax', N'CreatedAt', N'UpdatedAt') AND [object_id] = OBJECT_ID(N'[SalonSettings]'))
        SET IDENTITY_INSERT [SalonSettings] OFF;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261010195040_AddVatAndTips'
)
BEGIN
    CREATE INDEX [IX_Invoices_TipStaffId] ON [Invoices] ([TipStaffId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261010195040_AddVatAndTips'
)
BEGIN
    ALTER TABLE [Invoices] ADD CONSTRAINT [FK_Invoices_Staff_TipStaffId] FOREIGN KEY ([TipStaffId]) REFERENCES [Staff] ([Id]) ON DELETE NO ACTION;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261010195040_AddVatAndTips'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261010195040_AddVatAndTips', N'10.0.12');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261010210000_AddCustomerUserLink'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_Customers_UserId] ON [Customers] ([UserId]) WHERE [UserId] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261010210000_AddCustomerUserLink'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261010210000_AddCustomerUserLink', N'10.0.12');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261010230000_AddBookingClaims'
)
BEGIN
    CREATE TABLE [BookingClaims] (
        [Id] uniqueidentifier NOT NULL,
        [CustomerId] uniqueidentifier NOT NULL,
        [IdempotencyKey] nvarchar(100) NOT NULL,
        [RequestHash] nvarchar(64) NOT NULL,
        [AppointmentId] uniqueidentifier NULL,
        [CreatedAt] datetimeoffset NOT NULL,
        [UpdatedAt] datetimeoffset NULL,
        CONSTRAINT [PK_BookingClaims] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_BookingClaims_Appointments_AppointmentId] FOREIGN KEY ([AppointmentId]) REFERENCES [Appointments] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_BookingClaims_Customers_CustomerId] FOREIGN KEY ([CustomerId]) REFERENCES [Customers] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261010230000_AddBookingClaims'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_BookingClaims_AppointmentId] ON [BookingClaims] ([AppointmentId]) WHERE [AppointmentId] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261010230000_AddBookingClaims'
)
BEGIN
    CREATE UNIQUE INDEX [IX_BookingClaims_CustomerId_IdempotencyKey] ON [BookingClaims] ([CustomerId], [IdempotencyKey]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261010230000_AddBookingClaims'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261010230000_AddBookingClaims', N'10.0.12');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023144139_AddStaffSalaryAndSalarySlips'
)
BEGIN
    ALTER TABLE [Staff] ADD [BankAccountNumber] nvarchar(100) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023144139_AddStaffSalaryAndSalarySlips'
)
BEGIN
    ALTER TABLE [Staff] ADD [BankName] nvarchar(200) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023144139_AddStaffSalaryAndSalarySlips'
)
BEGIN
    ALTER TABLE [Staff] ADD [BasicSalary] decimal(18,2) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023144139_AddStaffSalaryAndSalarySlips'
)
BEGIN
    ALTER TABLE [Staff] ADD [IbanNumber] nvarchar(50) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023144139_AddStaffSalaryAndSalarySlips'
)
BEGIN
    ALTER TABLE [Staff] ADD [OtherAllowances] decimal(18,2) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023144139_AddStaffSalaryAndSalarySlips'
)
BEGIN
    ALTER TABLE [Staff] ADD [TotalSalary] decimal(18,2) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023144139_AddStaffSalaryAndSalarySlips'
)
BEGIN
    CREATE TABLE [SalarySlips] (
        [Id] uniqueidentifier NOT NULL,
        [StaffId] uniqueidentifier NOT NULL,
        [EmployeeName] nvarchar(201) NOT NULL,
        [EmployeeId] nvarchar(100) NULL,
        [SalaryMonth] int NOT NULL,
        [SalaryYear] int NOT NULL,
        [PayDate] date NOT NULL,
        [WorkingDays] decimal(4,1) NOT NULL,
        [TotalLeave] decimal(4,1) NOT NULL,
        [LeaveWithoutPay] decimal(4,1) NOT NULL,
        [LateMarks] int NOT NULL,
        [AgreedTotalSalary] decimal(18,2) NULL,
        [BasicSalary] decimal(18,2) NOT NULL,
        [HouseRentAllowance] decimal(18,2) NOT NULL,
        [OtherAllowance] decimal(18,2) NOT NULL,
        [Commission] decimal(18,2) NOT NULL,
        [LeaveDeduction] decimal(18,2) NOT NULL,
        [OtherDeductions] decimal(18,2) NOT NULL,
        [TotalEarnings] decimal(18,2) NOT NULL,
        [TotalDeductions] decimal(18,2) NOT NULL,
        [NetSalary] decimal(18,2) NOT NULL,
        [BankName] nvarchar(200) NULL,
        [AccountName] nvarchar(201) NOT NULL,
        [BankAccountNumber] nvarchar(100) NULL,
        [IbanNumber] nvarchar(50) NULL,
        [CreatedAt] datetimeoffset NOT NULL,
        [CreatedBy] uniqueidentifier NOT NULL,
        [Pdf] varbinary(max) NOT NULL,
        [TemplateVersion] nvarchar(20) NOT NULL DEFAULT N'1',
        CONSTRAINT [PK_SalarySlips] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_SalarySlips_Staff_StaffId] FOREIGN KEY ([StaffId]) REFERENCES [Staff] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023144139_AddStaffSalaryAndSalarySlips'
)
BEGIN
    CREATE UNIQUE INDEX [IX_SalarySlips_StaffId_SalaryYear_SalaryMonth] ON [SalarySlips] ([StaffId], [SalaryYear], [SalaryMonth]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023144139_AddStaffSalaryAndSalarySlips'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261023144139_AddStaffSalaryAndSalarySlips', N'10.0.12');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023194125_AddLoyaltyRewards'
)
BEGIN
    ALTER TABLE [Invoices] ADD [LoyaltyDiscount] decimal(18,2) NOT NULL DEFAULT 0.0;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023194125_AddLoyaltyRewards'
)
BEGIN
    ALTER TABLE [Invoices] ADD [LoyaltyPointsEarned] decimal(18,2) NOT NULL DEFAULT 0.0;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023194125_AddLoyaltyRewards'
)
BEGIN
    ALTER TABLE [Invoices] ADD [LoyaltyPointsRedeemed] decimal(18,2) NOT NULL DEFAULT 0.0;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023194125_AddLoyaltyRewards'
)
BEGIN
    ALTER TABLE [Invoices] ADD [Revision] int NOT NULL DEFAULT 0;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023194125_AddLoyaltyRewards'
)
BEGIN
    CREATE TABLE [CustomerLoyaltyTransactions] (
        [Id] uniqueidentifier NOT NULL,
        [Type] nvarchar(16) NOT NULL,
        [CustomerId] uniqueidentifier NOT NULL,
        [InvoiceId] uniqueidentifier NOT NULL,
        [Points] decimal(18,2) NOT NULL,
        [OccurredAt] datetime2 NOT NULL,
        [Description] nvarchar(500) NOT NULL,
        [EligibleSpend] decimal(18,2) NOT NULL,
        [EarningPercentage] decimal(5,2) NOT NULL,
        [PointValueAed] decimal(18,4) NOT NULL,
        [CreatedByUserId] uniqueidentifier NULL,
        [IdempotencyKey] nvarchar(100) NOT NULL,
        [ReversesTransactionId] uniqueidentifier NULL,
        CONSTRAINT [PK_CustomerLoyaltyTransactions] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_CustomerLoyaltyTransactions_EarningPercentage] CHECK (CAST([EarningPercentage] AS decimal(5,2)) BETWEEN 0 AND 100),
        CONSTRAINT [CK_CustomerLoyaltyTransactions_EligibleSpend] CHECK (CAST([EligibleSpend] AS decimal(18,2)) >= 0),
        CONSTRAINT [CK_CustomerLoyaltyTransactions_PointsAndType] CHECK (([Type] = 'Earn' AND CAST([Points] AS decimal(18,2)) > 0) OR ([Type] = 'Redeem' AND CAST([Points] AS decimal(18,2)) < 0) OR ([Type] = 'Reversal' AND CAST([Points] AS decimal(18,2)) <> 0)),
        CONSTRAINT [CK_CustomerLoyaltyTransactions_PointValueAed] CHECK (CAST([PointValueAed] AS decimal(18,4)) BETWEEN 0.0001 AND 1000),
        CONSTRAINT [FK_CustomerLoyaltyTransactions_CustomerLoyaltyTransactions_ReversesTransactionId] FOREIGN KEY ([ReversesTransactionId]) REFERENCES [CustomerLoyaltyTransactions] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_CustomerLoyaltyTransactions_Customers_CustomerId] FOREIGN KEY ([CustomerId]) REFERENCES [Customers] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_CustomerLoyaltyTransactions_Invoices_InvoiceId] FOREIGN KEY ([InvoiceId]) REFERENCES [Invoices] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_CustomerLoyaltyTransactions_Users_CreatedByUserId] FOREIGN KEY ([CreatedByUserId]) REFERENCES [Users] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023194125_AddLoyaltyRewards'
)
BEGIN
    CREATE TABLE [LoyaltySettings] (
        [Id] uniqueidentifier NOT NULL,
        [IsEnabled] bit NOT NULL,
        [EarningPercentage] decimal(5,2) NOT NULL,
        [PointValueAed] decimal(18,4) NOT NULL,
        [MinimumRedemptionPoints] decimal(18,2) NOT NULL,
        [MaximumRedemptionPercentage] decimal(5,2) NOT NULL,
        [AllowPartialRedemption] bit NOT NULL,
        [MinimumInvoiceAmount] decimal(18,2) NULL,
        [UpdatedByUserId] uniqueidentifier NULL,
        [Version] uniqueidentifier NOT NULL,
        [CreatedAt] datetimeoffset NOT NULL,
        [UpdatedAt] datetimeoffset NULL,
        CONSTRAINT [PK_LoyaltySettings] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_LoyaltySettings_EarningPercentage] CHECK (CAST([EarningPercentage] AS decimal(5,2)) BETWEEN 0 AND 100),
        CONSTRAINT [CK_LoyaltySettings_MaximumRedemptionPercentage] CHECK (CAST([MaximumRedemptionPercentage] AS decimal(5,2)) BETWEEN 0 AND 100),
        CONSTRAINT [CK_LoyaltySettings_MinimumInvoiceAmount] CHECK ([MinimumInvoiceAmount] IS NULL OR CAST([MinimumInvoiceAmount] AS decimal(18,2)) BETWEEN 0 AND 1000000000),
        CONSTRAINT [CK_LoyaltySettings_MinimumRedemptionPoints] CHECK (CAST([MinimumRedemptionPoints] AS decimal(18,2)) BETWEEN 0 AND 1000000000),
        CONSTRAINT [CK_LoyaltySettings_PointValueAed] CHECK (CAST([PointValueAed] AS decimal(18,4)) BETWEEN 0.0001 AND 1000),
        CONSTRAINT [FK_LoyaltySettings_Users_UpdatedByUserId] FOREIGN KEY ([UpdatedByUserId]) REFERENCES [Users] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023194125_AddLoyaltyRewards'
)
BEGIN
    CREATE INDEX [IX_CustomerLoyaltyTransactions_CreatedByUserId] ON [CustomerLoyaltyTransactions] ([CreatedByUserId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023194125_AddLoyaltyRewards'
)
BEGIN
    CREATE INDEX [IX_CustomerLoyaltyTransactions_CustomerId_OccurredAt] ON [CustomerLoyaltyTransactions] ([CustomerId], [OccurredAt]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023194125_AddLoyaltyRewards'
)
BEGIN
    CREATE UNIQUE INDEX [IX_CustomerLoyaltyTransactions_IdempotencyKey] ON [CustomerLoyaltyTransactions] ([IdempotencyKey]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023194125_AddLoyaltyRewards'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_CustomerLoyaltyTransactions_InvoiceId_Type] ON [CustomerLoyaltyTransactions] ([InvoiceId], [Type]) WHERE [Type] IN (''Earn'',''Redeem'')');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023194125_AddLoyaltyRewards'
)
BEGIN
    CREATE INDEX [IX_CustomerLoyaltyTransactions_ReversesTransactionId] ON [CustomerLoyaltyTransactions] ([ReversesTransactionId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023194125_AddLoyaltyRewards'
)
BEGIN
    CREATE INDEX [IX_LoyaltySettings_UpdatedByUserId] ON [LoyaltySettings] ([UpdatedByUserId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261023194125_AddLoyaltyRewards'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261023194125_AddLoyaltyRewards', N'10.0.12');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261116100720_AddCustomerMobileAuthentication'
)
BEGIN
    DROP INDEX [IX_Users_Email] ON [Users];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261116100720_AddCustomerMobileAuthentication'
)
BEGIN
    DECLARE @var nvarchar(max);
    SELECT @var = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Users]') AND [c].[name] = N'Email');
    IF @var IS NOT NULL EXEC(N'ALTER TABLE [Users] DROP CONSTRAINT ' + @var + ';');
    ALTER TABLE [Users] ALTER COLUMN [Email] nvarchar(256) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261116100720_AddCustomerMobileAuthentication'
)
BEGIN
    ALTER TABLE [Users] ADD [SecurityStamp] nvarchar(64) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261116100720_AddCustomerMobileAuthentication'
)
BEGIN
    ALTER TABLE [Customers] ADD [AccountStatus] nvarchar(30) NOT NULL DEFAULT N'PendingActivation';
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261116100720_AddCustomerMobileAuthentication'
)
BEGIN
    ALTER TABLE [Customers] ADD [MobileVerifiedAt] datetimeoffset NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261116100720_AddCustomerMobileAuthentication'
)
BEGIN
    ALTER TABLE [Customers] ADD [NormalizedPhoneNumber] nvarchar(16) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261116100720_AddCustomerMobileAuthentication'
)
BEGIN
    CREATE TABLE [CustomerVerificationCodes] (
        [Id] uniqueidentifier NOT NULL,
        [Purpose] nvarchar(30) NOT NULL,
        [PhoneNumber] nvarchar(16) NOT NULL,
        [CustomerId] uniqueidentifier NULL,
        [CodeHash] nvarchar(128) NOT NULL,
        [CreatedAt] datetimeoffset NOT NULL,
        [ExpiresAt] datetimeoffset NOT NULL,
        [AttemptCount] int NOT NULL,
        [VerifiedAt] datetimeoffset NULL,
        [TokenHash] nvarchar(128) NULL,
        [TokenExpiresAt] datetimeoffset NULL,
        [ConsumedAt] datetimeoffset NULL,
        CONSTRAINT [PK_CustomerVerificationCodes] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_CustomerVerificationCodes_Customers_CustomerId] FOREIGN KEY ([CustomerId]) REFERENCES [Customers] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261116100720_AddCustomerMobileAuthentication'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_Users_Email] ON [Users] ([Email]) WHERE [Email] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261116100720_AddCustomerMobileAuthentication'
)
BEGIN
    WITH Cleaned AS (
        SELECT c.Id, c.UserId, c.CreatedAt,
               CASE WHEN LEFT(LTRIM(c.PhoneNumber), 1) = '+' THEN 1 ELSE 0 END AS Intl,
               REPLACE(REPLACE(REPLACE(REPLACE(REPLACE(REPLACE(REPLACE(
                   LTRIM(RTRIM(c.PhoneNumber)), '+', ''), ' ', ''), '-', ''), '(', ''), ')', ''), '.', ''), '/', '') AS Digits
        FROM Customers c
        WHERE c.PhoneNumber IS NOT NULL
    ),
    Prefixed AS (
        SELECT Id, UserId, CreatedAt,
               CASE WHEN Intl = 0 AND Digits LIKE '00%' THEN 1 ELSE Intl END AS Intl,
               CASE WHEN Intl = 0 AND Digits LIKE '00%' THEN SUBSTRING(Digits, 3, 100) ELSE Digits END AS Digits
        FROM Cleaned
        WHERE Digits <> '' AND Digits NOT LIKE '%[^0-9]%'
    ),
    Local AS (
        SELECT Id, UserId, CreatedAt,
               CASE
                   WHEN Intl = 0 AND LEN(Digits) = 10 AND Digits LIKE '05%' THEN '971' + SUBSTRING(Digits, 2, 100)
                   WHEN Intl = 0 AND LEN(Digits) = 9 AND Digits LIKE '5%' THEN '971' + Digits
                   ELSE Digits
               END AS Digits
        FROM Prefixed
    ),
    Trunk AS (
        SELECT Id, UserId, CreatedAt,
               CASE WHEN Digits LIKE '9710%' THEN '971' + SUBSTRING(Digits, 5, 100) ELSE Digits END AS Digits
        FROM Local
    ),
    Valid AS (
        SELECT Id, UserId, CreatedAt, '+' + Digits AS Normalized
        FROM Trunk
        WHERE LEN(Digits) BETWEEN 8 AND 15
          AND Digits NOT LIKE '0%'
          AND (Digits NOT LIKE '971%' OR LEN(Digits) IN (11, 12))
    ),
    Ranked AS (
        SELECT Id, Normalized,
               ROW_NUMBER() OVER (
                   PARTITION BY Normalized
                   ORDER BY CASE WHEN UserId IS NULL THEN 1 ELSE 0 END, CreatedAt, Id) AS Position
        FROM Valid
    )
    UPDATE c
    SET c.NormalizedPhoneNumber = r.Normalized
    FROM Customers c
    INNER JOIN Ranked r ON r.Id = c.Id
    WHERE r.Position = 1;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261116100720_AddCustomerMobileAuthentication'
)
BEGIN
    UPDATE Customers SET AccountStatus = 'Active' WHERE UserId IS NOT NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261116100720_AddCustomerMobileAuthentication'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_Customers_NormalizedPhoneNumber] ON [Customers] ([NormalizedPhoneNumber]) WHERE [NormalizedPhoneNumber] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261116100720_AddCustomerMobileAuthentication'
)
BEGIN
    CREATE INDEX [IX_CustomerVerificationCodes_CustomerId] ON [CustomerVerificationCodes] ([CustomerId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261116100720_AddCustomerMobileAuthentication'
)
BEGIN
    CREATE INDEX [IX_CustomerVerificationCodes_PhoneNumber_Purpose_CreatedAt] ON [CustomerVerificationCodes] ([PhoneNumber], [Purpose], [CreatedAt]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261116100720_AddCustomerMobileAuthentication'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_CustomerVerificationCodes_TokenHash] ON [CustomerVerificationCodes] ([TokenHash]) WHERE [TokenHash] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261116100720_AddCustomerMobileAuthentication'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261116100720_AddCustomerMobileAuthentication', N'10.0.12');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261203142010_AddExpenses'
)
BEGIN
    CREATE TABLE [Expenses] (
        [Id] uniqueidentifier NOT NULL,
        [Name] nvarchar(200) NOT NULL,
        [Amount] decimal(18,2) NOT NULL,
        [ExpenseDate] date NOT NULL,
        [CreatedByUserId] uniqueidentifier NULL,
        [DeletedAt] datetimeoffset NULL,
        [CreatedAt] datetimeoffset NOT NULL,
        [UpdatedAt] datetimeoffset NULL,
        CONSTRAINT [PK_Expenses] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_Expenses_Amount] CHECK ([Amount] > 0),
        CONSTRAINT [FK_Expenses_Users_CreatedByUserId] FOREIGN KEY ([CreatedByUserId]) REFERENCES [Users] ([Id]) ON DELETE SET NULL
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261203142010_AddExpenses'
)
BEGIN
    CREATE INDEX [IX_Expenses_CreatedByUserId] ON [Expenses] ([CreatedByUserId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261203142010_AddExpenses'
)
BEGIN
    CREATE INDEX [IX_Expenses_ExpenseDate] ON [Expenses] ([ExpenseDate]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261203142010_AddExpenses'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261203142010_AddExpenses', N'10.0.12');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210064832_AddCampaigns'
)
BEGIN
    ALTER TABLE [Appointments] ADD [CampaignOfferId] uniqueidentifier NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210064832_AddCampaigns'
)
BEGIN
    ALTER TABLE [Appointments] ADD [OfferPriceSnapshot] decimal(18,2) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210064832_AddCampaigns'
)
BEGIN
    ALTER TABLE [Appointments] ADD [OfferTermsSnapshot] nvarchar(4000) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210064832_AddCampaigns'
)
BEGIN
    ALTER TABLE [Appointments] ADD [OfferTitleSnapshot] nvarchar(200) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210064832_AddCampaigns'
)
BEGIN
    CREATE TABLE [Campaigns] (
        [Id] uniqueidentifier NOT NULL,
        [Name] nvarchar(200) NOT NULL,
        [Type] nvarchar(20) NOT NULL,
        [Description] nvarchar(2000) NULL,
        [BannerImageUrl] nvarchar(1000) NULL,
        [StartsAt] datetimeoffset NOT NULL,
        [EndsAt] datetimeoffset NOT NULL,
        [PublishState] nvarchar(20) NOT NULL,
        [Theme] nvarchar(20) NOT NULL,
        [ShowFlashSection] bit NOT NULL,
        [ShowMonthlySection] bit NOT NULL,
        [DisplayOrder] int NOT NULL,
        [PublishedAt] datetimeoffset NULL,
        [CreatedAt] datetimeoffset NOT NULL,
        [UpdatedAt] datetimeoffset NULL,
        CONSTRAINT [PK_Campaigns] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210064832_AddCampaigns'
)
BEGIN
    CREATE TABLE [CampaignOffers] (
        [Id] uniqueidentifier NOT NULL,
        [CampaignId] uniqueidentifier NOT NULL,
        [Section] nvarchar(20) NOT NULL,
        [ServiceId] uniqueidentifier NOT NULL,
        [Title] nvarchar(200) NOT NULL,
        [Description] nvarchar(2000) NULL,
        [ImageUrl] nvarchar(1000) NULL,
        [OriginalPrice] decimal(18,2) NULL,
        [PromoPrice] decimal(18,2) NOT NULL,
        [ValidFrom] datetimeoffset NULL,
        [ValidUntil] datetimeoffset NULL,
        [BookingClosesAt] datetimeoffset NULL,
        [TotalSlots] int NULL,
        [MaxBookingsPerDay] int NULL,
        [EligibleDays] int NOT NULL,
        [WindowStart] time NULL,
        [WindowEnd] time NULL,
        [MinimumNoticeMinutes] int NOT NULL,
        [AvailabilityMode] nvarchar(20) NOT NULL,
        [Terms] nvarchar(4000) NULL,
        [DisplayOrder] int NOT NULL,
        [IsPaused] bit NOT NULL,
        [CreatedAt] datetimeoffset NOT NULL,
        [UpdatedAt] datetimeoffset NULL,
        CONSTRAINT [PK_CampaignOffers] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_CampaignOffers_Campaigns_CampaignId] FOREIGN KEY ([CampaignId]) REFERENCES [Campaigns] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_CampaignOffers_Services_ServiceId] FOREIGN KEY ([ServiceId]) REFERENCES [Services] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210064832_AddCampaigns'
)
BEGIN
    CREATE TABLE [CampaignOfferDates] (
        [CampaignOfferId] uniqueidentifier NOT NULL,
        [Date] date NOT NULL,
        CONSTRAINT [PK_CampaignOfferDates] PRIMARY KEY ([CampaignOfferId], [Date]),
        CONSTRAINT [FK_CampaignOfferDates_CampaignOffers_CampaignOfferId] FOREIGN KEY ([CampaignOfferId]) REFERENCES [CampaignOffers] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210064832_AddCampaigns'
)
BEGIN
    CREATE TABLE [CampaignOfferReservedSlots] (
        [Id] uniqueidentifier NOT NULL,
        [CampaignOfferId] uniqueidentifier NOT NULL,
        [StartsAt] datetimeoffset NOT NULL,
        [StaffId] uniqueidentifier NULL,
        CONSTRAINT [PK_CampaignOfferReservedSlots] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_CampaignOfferReservedSlots_CampaignOffers_CampaignOfferId] FOREIGN KEY ([CampaignOfferId]) REFERENCES [CampaignOffers] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_CampaignOfferReservedSlots_Staff_StaffId] FOREIGN KEY ([StaffId]) REFERENCES [Staff] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210064832_AddCampaigns'
)
BEGIN
    CREATE TABLE [CampaignOfferStaff] (
        [CampaignOfferId] uniqueidentifier NOT NULL,
        [StaffId] uniqueidentifier NOT NULL,
        CONSTRAINT [PK_CampaignOfferStaff] PRIMARY KEY ([CampaignOfferId], [StaffId]),
        CONSTRAINT [FK_CampaignOfferStaff_CampaignOffers_CampaignOfferId] FOREIGN KEY ([CampaignOfferId]) REFERENCES [CampaignOffers] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_CampaignOfferStaff_Staff_StaffId] FOREIGN KEY ([StaffId]) REFERENCES [Staff] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210064832_AddCampaigns'
)
BEGIN
    CREATE INDEX [IX_Appointments_CampaignOfferId_Status] ON [Appointments] ([CampaignOfferId], [Status]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210064832_AddCampaigns'
)
BEGIN
    CREATE INDEX [IX_CampaignOfferReservedSlots_CampaignOfferId_StartsAt] ON [CampaignOfferReservedSlots] ([CampaignOfferId], [StartsAt]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210064832_AddCampaigns'
)
BEGIN
    CREATE INDEX [IX_CampaignOfferReservedSlots_StaffId] ON [CampaignOfferReservedSlots] ([StaffId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210064832_AddCampaigns'
)
BEGIN
    CREATE INDEX [IX_CampaignOffers_CampaignId_Section_DisplayOrder] ON [CampaignOffers] ([CampaignId], [Section], [DisplayOrder]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210064832_AddCampaigns'
)
BEGIN
    CREATE INDEX [IX_CampaignOffers_ServiceId] ON [CampaignOffers] ([ServiceId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210064832_AddCampaigns'
)
BEGIN
    CREATE INDEX [IX_CampaignOfferStaff_StaffId] ON [CampaignOfferStaff] ([StaffId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210064832_AddCampaigns'
)
BEGIN
    CREATE INDEX [IX_Campaigns_PublishState_StartsAt_EndsAt] ON [Campaigns] ([PublishState], [StartsAt], [EndsAt]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210064832_AddCampaigns'
)
BEGIN
    ALTER TABLE [Appointments] ADD CONSTRAINT [FK_Appointments_CampaignOffers_CampaignOfferId] FOREIGN KEY ([CampaignOfferId]) REFERENCES [CampaignOffers] ([Id]) ON DELETE NO ACTION;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210064832_AddCampaigns'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261210064832_AddCampaigns', N'10.0.12');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210085835_AddPushNotifications'
)
BEGIN
    CREATE TABLE [CustomerPushPreferences] (
        [Id] uniqueidentifier NOT NULL,
        [CustomerId] uniqueidentifier NOT NULL,
        [PromotionsEnabled] bit NOT NULL,
        [AppointmentsEnabled] bit NOT NULL,
        [EngagementEnabled] bit NOT NULL,
        [CreatedAt] datetimeoffset NOT NULL,
        [UpdatedAt] datetimeoffset NULL,
        CONSTRAINT [PK_CustomerPushPreferences] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_CustomerPushPreferences_Customers_CustomerId] FOREIGN KEY ([CustomerId]) REFERENCES [Customers] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210085835_AddPushNotifications'
)
BEGIN
    CREATE TABLE [PushDevices] (
        [Id] uniqueidentifier NOT NULL,
        [CustomerId] uniqueidentifier NOT NULL,
        [Token] nvarchar(200) NOT NULL,
        [InstallationId] nvarchar(64) NULL,
        [Platform] nvarchar(20) NOT NULL,
        [AppVersion] nvarchar(40) NULL,
        [IsActive] bit NOT NULL,
        [LastRegisteredAt] datetimeoffset NOT NULL,
        [DeactivatedAt] datetimeoffset NULL,
        [DeactivationReason] nvarchar(60) NULL,
        [CreatedAt] datetimeoffset NOT NULL,
        [UpdatedAt] datetimeoffset NULL,
        CONSTRAINT [PK_PushDevices] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_PushDevices_Customers_CustomerId] FOREIGN KEY ([CustomerId]) REFERENCES [Customers] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210085835_AddPushNotifications'
)
BEGIN
    CREATE TABLE [PushNotifications] (
        [Id] uniqueidentifier NOT NULL,
        [Title] nvarchar(100) NOT NULL,
        [Message] nvarchar(300) NOT NULL,
        [ImageUrl] nvarchar(500) NULL,
        [Topic] nvarchar(40) NOT NULL,
        [AudienceKind] nvarchar(40) NOT NULL,
        [AudienceCategoryIds] nvarchar(2000) NULL,
        [AudienceInactiveDays] int NULL,
        [LinkTarget] nvarchar(30) NOT NULL,
        [LinkTargetId] uniqueidentifier NULL,
        [CampaignId] uniqueidentifier NULL,
        [CampaignOfferId] uniqueidentifier NULL,
        [Status] nvarchar(30) NOT NULL,
        [ScheduledFor] datetimeoffset NULL,
        [SendStartedAt] datetimeoffset NULL,
        [CompletedAt] datetimeoffset NULL,
        [TargetedDevices] int NOT NULL,
        [FailureReason] nvarchar(500) NULL,
        [CreatedByUserId] uniqueidentifier NULL,
        [SentByUserId] uniqueidentifier NULL,
        [ClaimedBy] nvarchar(100) NULL,
        [ClaimedAt] datetimeoffset NULL,
        [DeletedAt] datetimeoffset NULL,
        [CreatedAt] datetimeoffset NOT NULL,
        [UpdatedAt] datetimeoffset NULL,
        CONSTRAINT [PK_PushNotifications] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_PushNotifications_CampaignOffers_CampaignOfferId] FOREIGN KEY ([CampaignOfferId]) REFERENCES [CampaignOffers] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_PushNotifications_Campaigns_CampaignId] FOREIGN KEY ([CampaignId]) REFERENCES [Campaigns] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_PushNotifications_Users_CreatedByUserId] FOREIGN KEY ([CreatedByUserId]) REFERENCES [Users] ([Id]) ON DELETE SET NULL
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210085835_AddPushNotifications'
)
BEGIN
    CREATE TABLE [PushDeliveries] (
        [Id] uniqueidentifier NOT NULL,
        [NotificationId] uniqueidentifier NOT NULL,
        [DeviceId] uniqueidentifier NOT NULL,
        [CustomerId] uniqueidentifier NOT NULL,
        [IsTest] bit NOT NULL,
        [Status] nvarchar(20) NOT NULL,
        [AttemptCount] int NOT NULL,
        [TicketId] nvarchar(100) NULL,
        [SubmittedAt] datetimeoffset NULL,
        [ReceiptCheckedAt] datetimeoffset NULL,
        [ErrorCode] nvarchar(60) NULL,
        [ErrorMessage] nvarchar(500) NULL,
        [OpenedAt] datetimeoffset NULL,
        [CreatedAt] datetimeoffset NOT NULL,
        [UpdatedAt] datetimeoffset NULL,
        CONSTRAINT [PK_PushDeliveries] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_PushDeliveries_PushDevices_DeviceId] FOREIGN KEY ([DeviceId]) REFERENCES [PushDevices] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_PushDeliveries_PushNotifications_NotificationId] FOREIGN KEY ([NotificationId]) REFERENCES [PushNotifications] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210085835_AddPushNotifications'
)
BEGIN
    CREATE UNIQUE INDEX [IX_CustomerPushPreferences_CustomerId] ON [CustomerPushPreferences] ([CustomerId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210085835_AddPushNotifications'
)
BEGIN
    CREATE INDEX [IX_PushDeliveries_CustomerId] ON [PushDeliveries] ([CustomerId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210085835_AddPushNotifications'
)
BEGIN
    CREATE INDEX [IX_PushDeliveries_DeviceId] ON [PushDeliveries] ([DeviceId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210085835_AddPushNotifications'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_PushDeliveries_NotificationId_DeviceId] ON [PushDeliveries] ([NotificationId], [DeviceId]) WHERE [IsTest] = 0');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210085835_AddPushNotifications'
)
BEGIN
    CREATE INDEX [IX_PushDeliveries_NotificationId_Status] ON [PushDeliveries] ([NotificationId], [Status]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210085835_AddPushNotifications'
)
BEGIN
    CREATE INDEX [IX_PushDeliveries_Status_ReceiptCheckedAt] ON [PushDeliveries] ([Status], [ReceiptCheckedAt]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210085835_AddPushNotifications'
)
BEGIN
    CREATE INDEX [IX_PushDevices_CustomerId_IsActive] ON [PushDevices] ([CustomerId], [IsActive]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210085835_AddPushNotifications'
)
BEGIN
    CREATE INDEX [IX_PushDevices_InstallationId] ON [PushDevices] ([InstallationId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210085835_AddPushNotifications'
)
BEGIN
    CREATE UNIQUE INDEX [IX_PushDevices_Token] ON [PushDevices] ([Token]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210085835_AddPushNotifications'
)
BEGIN
    CREATE INDEX [IX_PushNotifications_CampaignId] ON [PushNotifications] ([CampaignId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210085835_AddPushNotifications'
)
BEGIN
    CREATE INDEX [IX_PushNotifications_CampaignOfferId] ON [PushNotifications] ([CampaignOfferId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210085835_AddPushNotifications'
)
BEGIN
    CREATE INDEX [IX_PushNotifications_CreatedByUserId] ON [PushNotifications] ([CreatedByUserId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210085835_AddPushNotifications'
)
BEGIN
    CREATE INDEX [IX_PushNotifications_Status_ScheduledFor] ON [PushNotifications] ([Status], [ScheduledFor]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210085835_AddPushNotifications'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261210085835_AddPushNotifications', N'10.0.12');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210122611_AddPushReminderChannel'
)
BEGIN
    DROP INDEX [IX_AppointmentReminders_AppointmentId_ReminderType_ScheduledAt] ON [AppointmentReminders];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210122611_AddPushReminderChannel'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_AppointmentReminders_AppointmentId_ReminderType_Channel_ScheduledAt] ON [AppointmentReminders] ([AppointmentId], [ReminderType], [Channel], [ScheduledAt]) WHERE [Status] = ''Pending''');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261210122611_AddPushReminderChannel'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261210122611_AddPushReminderChannel', N'10.0.12');
END;

COMMIT;
GO

