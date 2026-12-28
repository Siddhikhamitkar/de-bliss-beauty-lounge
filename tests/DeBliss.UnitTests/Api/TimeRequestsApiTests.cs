using System.Net;
using System.Net.Http.Json;
using DeBliss.Application.Identity;
using DeBliss.Application.Scheduling;
using DeBliss.Application.Settings.Dtos;
using DeBliss.Domain.Scheduling;
using Microsoft.EntityFrameworkCore;

namespace DeBliss.UnitTests.Api;

/// <summary>
/// "Can you fit me in?" requests over the real pipeline: the customer's request
/// and its rules (quarter hours, the request window, enough notice, one per day),
/// reception's list and badge count, accepting (with the staff member's calendar
/// respected unless reception fits the customer in anyway), declining with a
/// message, cancelling, expiry — and the WhatsApp number the links use.
/// </summary>
public sealed class TimeRequestsApiTests : ApiTestBase
{
    private const string Password = "Test#Customer123";

    private static readonly TimeZoneInfo SalonZone = TimeZoneInfo.FindSystemTimeZoneById("Asia/Dubai");

    private int _customerSequence;

    public TimeRequestsApiTests()
    {
        Factory.SeedRoleAsync(RoleNames.Customer).GetAwaiter().GetResult();
    }

    [Fact]
    public async Task A_customer_asks_for_a_time_and_reception_sees_it_waiting()
    {
        var (_, serviceId, day) = await ArrangeAsync();
        var customer = await NewCustomerAsync();

        var created = await CreateAsync(customer, serviceId, SalonTime(day, 11), "Any time after 11 is fine");

        Assert.Equal("Pending", created.Status);
        Assert.Equal("Signature Cut", created.ServiceName);
        // Unanswered requests close 15 minutes before the time.
        Assert.Equal(SalonTime(day, 10, 45), created.ExpiresAt);

        var mine = await ReadAsync<List<TimeRequestDto>>(await customer.GetAsync("/api/customer/time-requests"));
        Assert.Single(mine);

        var list = await ReadAsync<List<SalonTimeRequestDto>>(await Client.GetAsync("/api/time-requests?openOnly=true"));
        var row = Assert.Single(list);
        Assert.Equal("Test Customer", row.CustomerName);
        Assert.Equal("Any time after 11 is fine", row.Note);

        var count = await ReadAsync<TimeRequestCountDto>(await Client.GetAsync("/api/time-requests/open-count"));
        Assert.Equal(1, count.Open);
        customer.Dispose();
    }

    [Fact]
    public async Task Requests_must_be_on_the_quarter_hour_inside_the_window_and_with_enough_notice()
    {
        var (_, serviceId, day) = await ArrangeAsync();
        using var customer = await NewCustomerAsync();

        Assert.Equal(HttpStatusCode.BadRequest, (await PostAsync(customer, serviceId, SalonTime(day, 11, 10))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PostAsync(customer, serviceId, SalonTime(day, 9, 30))).StatusCode);
        // A one-hour treatment starting at 21:15 would end after 22:00.
        Assert.Equal(HttpStatusCode.BadRequest, (await PostAsync(customer, serviceId, SalonTime(day, 21, 15))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PostAsync(customer, serviceId, DateTimeOffset.UtcNow.AddMinutes(30))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PostAsync(customer, serviceId, SalonTime(day.AddDays(70), 11))).StatusCode);

        Assert.Equal(HttpStatusCode.Created, (await PostAsync(customer, serviceId, SalonTime(day, 21))).StatusCode);
    }

    [Fact]
    public async Task A_customer_has_one_waiting_request_per_day()
    {
        var (_, serviceId, day) = await ArrangeAsync();
        using var customer = await NewCustomerAsync();

        await CreateAsync(customer, serviceId, SalonTime(day, 11));

        var sameDay = await PostAsync(customer, serviceId, SalonTime(day, 15));
        Assert.Equal(HttpStatusCode.Conflict, sameDay.StatusCode);

        Assert.Equal(HttpStatusCode.Created, (await PostAsync(customer, serviceId, SalonTime(day.AddDays(7), 11))).StatusCode);
    }

    [Fact]
    public async Task Accepting_books_the_customer_with_the_chosen_staff_member()
    {
        var (staffId, serviceId, day) = await ArrangeAsync();
        using var customer = await NewCustomerAsync();
        var request = await CreateAsync(customer, serviceId, SalonTime(day, 11), "Window seat please");

        var accept = await Client.PostAsJsonAsync($"/api/time-requests/{request.Id}/accept", new { staffId });

        Assert.Equal(HttpStatusCode.OK, accept.StatusCode);
        var accepted = await ReadAsync<SalonTimeRequestDto>(accept);
        Assert.Equal("Accepted", accepted.Status);
        Assert.NotNull(accepted.AppointmentId);

        await using var db = Factory.Database.CreateContext();
        var appointment = await db.Appointments.Include(row => row.Services).SingleAsync(row => row.Id == accepted.AppointmentId);
        Assert.Equal(request.RequestedStartsAt, appointment.StartsAt);
        Assert.Equal(AppointmentSource.Online, appointment.Source);
        Assert.Equal(staffId, Assert.Single(appointment.Services).StaffId);
        Assert.Contains("Window seat please", appointment.Notes);

        var mine = Assert.Single(await ReadAsync<List<TimeRequestDto>>(await customer.GetAsync("/api/customer/time-requests")));
        Assert.Equal("Accepted", mine.Status);
        Assert.Equal(accepted.AppointmentId, mine.AppointmentId);
    }

    [Fact]
    public async Task A_busy_staff_member_is_refused_unless_reception_fits_the_customer_in_anyway()
    {
        var (staffId, serviceId, day) = await ArrangeAsync();
        using var customer = await NewCustomerAsync();
        var request = await CreateAsync(customer, serviceId, SalonTime(day, 11));

        var existing = await Client.PostAsJsonAsync("/api/appointments", new
        {
            walkInCustomerName = "Walk-in",
            startsAt = SalonTime(day, 11),
            services = new[] { new { serviceId, staffId } },
        });
        Assert.Equal(HttpStatusCode.Created, existing.StatusCode);

        var refused = await Client.PostAsJsonAsync($"/api/time-requests/{request.Id}/accept", new { staffId });
        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);

        var stillOpen = await ReadAsync<List<SalonTimeRequestDto>>(await Client.GetAsync("/api/time-requests?openOnly=true"));
        Assert.Single(stillOpen);

        var fitted = await Client.PostAsJsonAsync($"/api/time-requests/{request.Id}/accept", new { staffId, fitInAnyway = true });
        Assert.Equal(HttpStatusCode.OK, fitted.StatusCode);
    }

    [Fact]
    public async Task Reception_can_move_the_time_when_accepting()
    {
        var (staffId, serviceId, day) = await ArrangeAsync();
        using var customer = await NewCustomerAsync();
        var request = await CreateAsync(customer, serviceId, SalonTime(day, 11));

        var accepted = await ReadAsync<SalonTimeRequestDto>(await Client.PostAsJsonAsync(
            $"/api/time-requests/{request.Id}/accept", new { staffId, startsAt = SalonTime(day, 11, 30) }));

        await using var db = Factory.Database.CreateContext();
        var appointment = await db.Appointments.SingleAsync(row => row.Id == accepted.AppointmentId);
        Assert.Equal(SalonTime(day, 11, 30), appointment.StartsAt);
    }

    [Fact]
    public async Task Declining_tells_the_customer_and_closes_the_request()
    {
        var (staffId, serviceId, day) = await ArrangeAsync();
        using var customer = await NewCustomerAsync();
        var request = await CreateAsync(customer, serviceId, SalonTime(day, 11));

        var decline = await Client.PostAsJsonAsync($"/api/time-requests/{request.Id}/decline",
            new { message = "Sorry, fully booked. 3 PM is free if that suits." });

        Assert.Equal(HttpStatusCode.OK, decline.StatusCode);

        var mine = Assert.Single(await ReadAsync<List<TimeRequestDto>>(await customer.GetAsync("/api/customer/time-requests")));
        Assert.Equal("Declined", mine.Status);
        Assert.Equal("Sorry, fully booked. 3 PM is free if that suits.", mine.ReplyMessage);

        Assert.Equal(HttpStatusCode.Conflict,
            (await Client.PostAsJsonAsync($"/api/time-requests/{request.Id}/accept", new { staffId })).StatusCode);
        Assert.Empty(await ReadAsync<List<SalonTimeRequestDto>>(await Client.GetAsync("/api/time-requests?openOnly=true")));
    }

    [Fact]
    public async Task A_cancelled_or_expired_request_can_no_longer_be_answered()
    {
        var (staffId, serviceId, day) = await ArrangeAsync();
        using var customer = await NewCustomerAsync();
        var cancelled = await CreateAsync(customer, serviceId, SalonTime(day, 11));
        var expiring = await CreateAsync(customer, serviceId, SalonTime(day.AddDays(7), 11));

        var cancel = await customer.PostAsync($"/api/customer/time-requests/{cancelled.Id}/cancel", null);
        Assert.Equal("Cancelled", (await ReadAsync<TimeRequestDto>(cancel)).Status);

        await using (var db = Factory.Database.CreateContext())
        {
            var row = await db.TimeRequests.SingleAsync(candidate => candidate.Id == expiring.Id);
            row.ExpiresAt = DateTimeOffset.UtcNow.AddMinutes(-1);
            await db.SaveChangesAsync();
        }

        Assert.Equal(HttpStatusCode.Conflict,
            (await Client.PostAsJsonAsync($"/api/time-requests/{cancelled.Id}/accept", new { staffId })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict,
            (await Client.PostAsJsonAsync($"/api/time-requests/{expiring.Id}/decline", new { })).StatusCode);

        var count = await ReadAsync<TimeRequestCountDto>(await Client.GetAsync("/api/time-requests/open-count"));
        Assert.Equal(0, count.Open);

        var mine = await ReadAsync<List<TimeRequestDto>>(await customer.GetAsync("/api/customer/time-requests"));
        Assert.Contains(mine, item => item.Id == expiring.Id && item.Status == "Expired");
    }

    [Fact]
    public async Task Accepting_needs_a_staff_member()
    {
        var (_, serviceId, day) = await ArrangeAsync();
        using var customer = await NewCustomerAsync();
        var request = await CreateAsync(customer, serviceId, SalonTime(day, 11));

        Assert.Equal(HttpStatusCode.BadRequest,
            (await Client.PostAsJsonAsync($"/api/time-requests/{request.Id}/accept", new { })).StatusCode);
    }

    [Fact]
    public async Task Customers_only_see_and_cancel_their_own_requests()
    {
        var (_, serviceId, day) = await ArrangeAsync();
        using var first = await NewCustomerAsync();
        using var second = await NewCustomerAsync();
        var request = await CreateAsync(first, serviceId, SalonTime(day, 11));

        Assert.Empty(await ReadAsync<List<TimeRequestDto>>(await second.GetAsync("/api/customer/time-requests")));
        Assert.Equal(HttpStatusCode.NotFound,
            (await second.PostAsync($"/api/customer/time-requests/{request.Id}/cancel", null)).StatusCode);

        using var anonymous = AnonymousClient;
        Assert.Equal(HttpStatusCode.Unauthorized, (await PostAsync(anonymous, serviceId, SalonTime(day, 11))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await first.GetAsync("/api/time-requests")).StatusCode);
    }

    [Fact]
    public async Task The_owner_sets_the_whatsapp_number_the_website_and_app_show()
    {
        using var anonymous = AnonymousClient;
        var before = await ReadAsync<PublicSalonContactDto>(await anonymous.GetAsync("/api/public/salon-contact"));
        Assert.Null(before.WhatsAppNumber);
        Assert.Equal("10:00", before.RequestWindowStart);
        Assert.Equal("22:00", before.RequestWindowEnd);

        Assert.Equal(HttpStatusCode.BadRequest,
            (await Client.PutAsJsonAsync("/api/settings/contact", new { whatsAppNumber = "not a number" })).StatusCode);

        var saved = await Client.PutAsJsonAsync("/api/settings/contact", new { whatsAppNumber = "050 280 1187" });
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);

        var after = await ReadAsync<PublicSalonContactDto>(await anonymous.GetAsync("/api/public/salon-contact"));
        Assert.Equal("+971502801187", after.WhatsAppNumber);

        await Client.PutAsJsonAsync("/api/settings/contact", new { whatsAppNumber = "" });
        Assert.Null((await ReadAsync<PublicSalonContactDto>(await anonymous.GetAsync("/api/public/salon-contact"))).WhatsAppNumber);
    }

    private static DateTimeOffset SalonTime(DateOnly date, int hour, int minute = 0)
    {
        var local = date.ToDateTime(new TimeOnly(hour, minute));
        return new DateTimeOffset(local, SalonZone.GetUtcOffset(local));
    }

    private async Task<(Guid StaffId, Guid ServiceId, DateOnly Day)> ArrangeAsync()
    {
        var staffId = await Factory.SeedStaffAsync("Sara", "Stylist", jobTitle: "Senior Stylist", email: "sara@debliss.test", calendarColor: "#3366ff");
        var categoryId = await Factory.SeedCategoryAsync("Hair");
        var serviceId = await Factory.SeedServiceAsync(categoryId, "Signature Cut", 120m, 60, staffIds: [staffId], isOnlineBookable: true);
        await Factory.SeedWorkingHoursAsync(staffId, DayOfWeek.Tuesday, new TimeSpan(9, 0, 0), new TimeSpan(17, 0, 0));

        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, SalonZone).DateTime);
        var daysAhead = ((int)DayOfWeek.Tuesday - (int)today.DayOfWeek + 7) % 7;

        return (staffId, serviceId, daysAhead == 0 ? today.AddDays(7) : today.AddDays(daysAhead));
    }

    private async Task<HttpClient> NewCustomerAsync()
    {
        var (client, _) = await ActivateCustomerAsync($"+971 50 620 {++_customerSequence:0000}", Password);
        return client;
    }

    private static Task<HttpResponseMessage> PostAsync(HttpClient client, Guid serviceId, DateTimeOffset startsAt, string? note = null) =>
        client.PostAsJsonAsync("/api/customer/time-requests", new { serviceId, startsAt, note });

    private static async Task<TimeRequestDto> CreateAsync(HttpClient client, Guid serviceId, DateTimeOffset startsAt, string? note = null)
    {
        var response = await PostAsync(client, serviceId, startsAt, note);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await ReadAsync<TimeRequestDto>(response);
    }

    private sealed record TimeRequestCountDto(int Open);
}
