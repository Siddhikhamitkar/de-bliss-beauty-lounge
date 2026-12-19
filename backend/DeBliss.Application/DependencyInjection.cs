using DeBliss.Application.Billing;
using DeBliss.Application.Customers;
using DeBliss.Application.Dashboard;
using DeBliss.Application.Expenses;
using DeBliss.Application.Identity;
using DeBliss.Application.Imports;
using DeBliss.Application.Inventory;
using DeBliss.Application.Notifications;
using DeBliss.Application.Notifications.Ports;
using DeBliss.Application.Scheduling;
using DeBliss.Application.ServiceCatalogue;
using DeBliss.Application.Settings;
using DeBliss.Application.Staffing;
using Microsoft.Extensions.DependencyInjection;

namespace DeBliss.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddScoped<IServiceCategoryService, ServiceCategoryService>();
        services.AddScoped<IServiceCatalogueService, ServiceCatalogueService>();
        services.AddScoped<IServiceBundleService, ServiceBundleService>();
        services.AddScoped<IStaffService, StaffService>();
        services.AddScoped<ISalarySlipService, SalarySlipService>();
        services.AddScoped<IStaffScheduleService, StaffScheduleService>();
        services.AddScoped<IStaffAvailabilityService, StaffAvailabilityService>();
        services.AddScoped<IStaffAttendanceService, StaffAttendanceService>();
        services.AddScoped<IStaffMobileService, StaffMobileService>();
        services.AddScoped<IStaffVisitService, StaffVisitService>();
        services.AddScoped<IStaffAppAccessService, StaffAppAccessService>();
        services.AddScoped<ICustomerService, CustomerService>();
        services.AddScoped<IAppointmentService, AppointmentService>();
        services.AddScoped<ICalendarService, CalendarService>();
        services.AddScoped<ICustomerBookingService, CustomerBookingService>();
        services.AddScoped<IPublicAvailabilityService, PublicAvailabilityService>();
        services.AddScoped<IInvoiceService, InvoiceService>();
        services.AddScoped<DeBliss.Application.Loyalty.ILoyaltyService, DeBliss.Application.Loyalty.LoyaltyService>();
        services.AddScoped<ICouponService, CouponService>();
        services.AddScoped<DeBliss.Application.Marketing.ICampaignService, DeBliss.Application.Marketing.CampaignService>();
        services.AddScoped<DeBliss.Application.Marketing.IPublicCampaignService, DeBliss.Application.Marketing.PublicCampaignService>();
        services.AddScoped<ISettingsService, SettingsService>();
        services.AddScoped<IInventoryService, InventoryService>();
        services.AddScoped<IReceptionistDashboardService, ReceptionistDashboardService>();
        services.AddScoped<IOwnerDashboardService, OwnerDashboardService>();
        services.AddScoped<ISalesSummaryService, SalesSummaryService>();
        services.AddScoped<IExpenseService, ExpenseService>();
        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<ICustomerAccessService, CustomerAccessService>();
        services.AddScoped<ICustomerAccountService, CustomerAccountService>();
        services.AddScoped<IAppSessionService, AppSessionService>();
        services.AddScoped<Scheduling.ITimeRequestService, Scheduling.TimeRequestService>();
        services.AddOptions<CustomerOtpOptions>();
        services.AddScoped<ReminderPlanner>();
        services.AddScoped<IReminderDispatchService, ReminderDispatchService>();
        services.AddScoped<DeBliss.Application.Notifications.Push.ICustomerPushService, DeBliss.Application.Notifications.Push.CustomerPushService>();
        services.AddScoped<DeBliss.Application.Notifications.Push.IPushNotificationService, DeBliss.Application.Notifications.Push.PushNotificationService>();
        services.AddScoped<DeBliss.Application.Notifications.Push.IPushDispatchService, DeBliss.Application.Notifications.Push.PushDispatchService>();
        services.AddScoped<DeBliss.Application.Notifications.Push.IAppointmentPushService, DeBliss.Application.Notifications.Push.AppointmentPushService>();
        services.AddScoped<DeBliss.Application.Notifications.Push.AppointmentPushComposer>();
        services.AddScoped<IReminderSettingsService, ReminderSettingsService>();
        services.AddScoped<IReminderHistoryService, ReminderHistoryService>();
        services.AddScoped<ICustomerImportService, CustomerImportService>();
        services.AddScoped<IInventoryImportService, InventoryImportService>();
        services.AddScoped<IServiceImportService, ServiceImportService>();

        return services;
    }
}
