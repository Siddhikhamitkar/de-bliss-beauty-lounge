using DeBliss.Application.Billing.Ports;
using DeBliss.Application.Common.Interfaces;
using DeBliss.Application.Customers.Ports;
using DeBliss.Application.Dashboard.Ports;
using DeBliss.Application.Expenses.Ports;
using DeBliss.Application.Identity.Ports;
using DeBliss.Application.Inventory.Ports;
using DeBliss.Application.Imports;
using DeBliss.Application.Notifications;
using DeBliss.Application.Notifications.Ports;
using DeBliss.Application.Scheduling;
using DeBliss.Application.Scheduling.Ports;
using DeBliss.Application.ServiceCatalogue.Ports;
using DeBliss.Application.Settings.Ports;
using DeBliss.Application.Staffing.Ports;
using DeBliss.Infrastructure.Notifications;
using DeBliss.Infrastructure.Imports;
using DeBliss.Infrastructure.Scheduling;
using DeBliss.Infrastructure.Persistence;
using DeBliss.Infrastructure.Persistence.Interceptors;
using DeBliss.Infrastructure.Persistence.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace DeBliss.Infrastructure;

public static class DependencyInjection
{
    public const string ConnectionStringName = "DeBlissDb";

    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString(ConnectionStringName)
            ?? throw new InvalidOperationException(
                $"Connection string '{ConnectionStringName}' is not configured.");

        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<AuditableEntityInterceptor>();

        services.AddDbContext<DeBlissDbContext>((provider, options) => options
            .UseSqlServer(connectionString, sql =>
                sql.MigrationsAssembly(typeof(DeBlissDbContext).Assembly.FullName))
            .AddInterceptors(provider.GetRequiredService<AuditableEntityInterceptor>()));

        services.AddScoped<IUnitOfWork>(provider => provider.GetRequiredService<DeBlissDbContext>());

        services.AddSingleton<ISalonTimeZone, ConfiguredSalonTimeZone>();

        // Stateless spreadsheet mechanics behind the import feature.
        services.AddSingleton<IImportFiles, ClosedXmlImportFiles>();

        services.AddScoped<IServiceCategoryRepository, ServiceCategoryRepository>();
        services.AddScoped<IServiceRepository, ServiceRepository>();
        services.AddScoped<IServiceBundleRepository, ServiceBundleRepository>();
        services.AddScoped<IStaffDirectory, StaffDirectory>();
        services.AddScoped<IStaffRepository, StaffRepository>();
        services.AddScoped<ISalarySlipRepository, SalarySlipRepository>();
        services.AddSingleton<ISalarySlipPdf, DeBliss.Infrastructure.Staffing.SalarySlipPdf>();
        services.AddScoped<IScheduleRepository, ScheduleRepository>();
        services.AddScoped<IStaffAttendanceRepository, StaffAttendanceRepository>();
        services.AddScoped<ICustomerRepository, CustomerRepository>();
        services.AddScoped<IAppointmentRepository, AppointmentRepository>();
        services.AddScoped<IAppointmentConflictPort, AppointmentRepository>();
        services.AddScoped<IStaffAppointmentPort, AppointmentRepository>();
        services.AddScoped<IBookingClaimRepository, BookingClaimRepository>();
        services.AddScoped<IInvoiceRepository, InvoiceRepository>();
        services.AddScoped<DeBliss.Application.Loyalty.Ports.ILoyaltyRepository, LoyaltyRepository>();
        services.AddScoped<ICouponRepository, CouponRepository>();
        services.AddScoped<DeBliss.Application.Marketing.Ports.ICampaignRepository, CampaignRepository>();
        services.AddScoped<IInventoryRepository, InventoryRepository>();
        services.AddScoped<ISalonSettingsRepository, SalonSettingsRepository>();
        services.AddScoped<IDashboardReadStore, DashboardReadStore>();
        services.AddScoped<IOwnerDashboardReadStore, OwnerDashboardReadStore>();
        services.AddScoped<ISalesSummaryReadStore, SalesSummaryReadStore>();
        services.AddScoped<IExpenseRepository, ExpenseRepository>();
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<IAppointmentReminderRepository, AppointmentReminderRepository>();
        services.AddScoped<IReminderChannelDirectory, ReminderChannelDirectory>();
        services.AddScoped<IReminderRuleRepository, ReminderRuleRepository>();

        // One identity per process run: the machine + PID + a run guid make
        // stale claims from an earlier process distinguishable from live ones.
        services.AddSingleton(ReminderWorkerIdentity.Create());

        services.AddScoped(provider =>
        {
            var salonName = configuration["Reminders:SalonName"];

            return new ReminderMessageComposer(
                string.IsNullOrWhiteSpace(salonName) ? "DeBliss" : salonName,
                provider.GetRequiredService<TimeProvider>());
        });

        // The WhatsApp delivery port: the only Twilio-facing registration.
        // The options read the 'Twilio' section raw so credentials arrive via
        // environment variables, and the hosted service drives the dispatch
        // loop in the background.
        services.AddSingleton(TwilioWhatsAppOptions.FromConfiguration(configuration));
        services.AddSingleton<INotificationProvider, TwilioWhatsAppProvider>();
        services.AddHostedService<ReminderDispatchWorker>();

        // Push notifications through Expo. The access token (optional, Expo
        // "enhanced push security") comes only from configuration or environment
        // variables (Push__ExpoAccessToken), never from code or the app.
        var pushOptions = PushOptionsReader.Read(configuration);
        services.AddSingleton(pushOptions);
        services.AddSingleton<DeBliss.Application.Notifications.Push.Ports.IExpoPushClient>(
            new ExpoPushClient(configuration["Push:ExpoAccessToken"]));
        services.AddScoped<DeBliss.Application.Notifications.Push.Ports.IPushRepository, PushRepository>();
        services.AddHostedService<PushDispatchWorker>();

        // Customer one-time codes (activation, password reset, number change).
        var otpSender = CustomerOtpSenderOptions.FromConfiguration(configuration);
        services.AddSingleton(otpSender);
        services.AddSingleton<DeBliss.Application.Identity.Ports.ICustomerOtpSender>(provider =>
            otpSender.CreateSender(provider.GetRequiredService<Microsoft.Extensions.Logging.ILoggerFactory>()));
        services.AddScoped<DeBliss.Application.Identity.Ports.ICustomerVerificationCodeRepository, CustomerVerificationCodeRepository>();
        services.AddScoped<DeBliss.Application.Identity.Ports.IAppSessionRepository, AppSessionRepository>();
        services.AddScoped<DeBliss.Application.Scheduling.TimeRequests.ITimeRequestRepository, TimeRequestRepository>();

        return services;
    }
}
