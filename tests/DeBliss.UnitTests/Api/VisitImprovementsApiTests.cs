using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DeBliss.Application.Identity;
using DeBliss.Application.Scheduling.Dtos;
using DeBliss.Domain.Scheduling;
using Microsoft.EntityFrameworkCore;

namespace DeBliss.UnitTests.Api;

/// <summary>
/// Booking several treatments in one visit, customer times on the salon clock,
/// the real start and end of a visit, and the front desk's list of past visits
/// that still need a status.
/// </summary>
public sealed class VisitImprovementsApiTests : ApiTestBase
{
    private const string Password = "Test#Customer123";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static readonly TimeZoneInfo SalonZone = TimeZoneInfo.FindSystemTimeZoneById("Asia/Dubai");

    private int _customerSequence;

    public VisitImprovementsApiTests()
    {
        Factory.SeedRoleAsync(RoleNames.Customer).GetAwaiter().GetResult();
    }

    private static DateOnly NextTuesday()
    {
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, SalonZone).DateTime);
        var ahead = ((int)DayOfWeek.Tuesday - (int)today.DayOfWeek + 7) % 7;
        return today.AddDays(ahead == 0 ? 7 : ahead);
    }

    private static DateTimeOffset Salon(DateOnly date, int hour, int minute = 0) =>
        new(date.ToDateTime(new TimeOnly(hour, minute)), TimeSpan.FromHours(4));

    /// <summary>Sara cuts and colours; Lina only colours. Both work 9–17 on Tuesdays.</summary>
    private async Task<(Guid Sara, Guid Lina, Guid Cut, Guid Colour, DateOnly Day)> ArrangeAsync()
    {
        var sara = await Factory.SeedStaffAsync("Sara", "Stylist", email: "sara@debliss.test");
        var lina = await Factory.SeedStaffAsync("Lina", "Colourist", email: "lina@debliss.test");
        var category = await Factory.SeedCategoryAsync("Hair");
        var cut = await Factory.SeedServiceAsync(category, "Signature Cut", 120m, 60, staffIds: [sara], isOnlineBookable: true);
        var colour = await Factory.SeedServiceAsync(category, "Root Colour", 150m, 60, staffIds: [lina, sara], isOnlineBookable: true);
        await Factory.SeedWorkingHoursAsync(sara, DayOfWeek.Tuesday, new TimeSpan(9, 0, 0), new TimeSpan(17, 0, 0));
        await Factory.SeedWorkingHoursAsync(lina, DayOfWeek.Tuesday, new TimeSpan(9, 0, 0), new TimeSpan(17, 0, 0));
        return (sara, lina, cut, colour, NextTuesday());
    }

    private async Task<HttpClient> CustomerAsync()
    {
        var (client, _) = await ActivateCustomerAsync($"+971 50 630 {++_customerSequence:0000}", Password);
        return client;
    }

    private static async Task<HttpResponseMessage> BookAsync(HttpClient client, object body, string key)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/customer/appointments")
        {
            Content = JsonContent.Create(body),
        };
        request.Headers.Add("Idempotency-Key", key);
        return await client.SendAsync(request);
    }

    private sealed record Line(string ServiceName, int DurationMinutes, decimal UnitPrice, string? StaffDisplayName);

    private sealed record Confirmation(
        Guid AppointmentId,
        string ServiceName,
        DateTimeOffset StartsAt,
        DateTimeOffset EndsAt,
        string? StaffDisplayName,
        decimal Price,
        List<Line>? Services);

    private sealed record Slot(DateTimeOffset StartsAt, DateTimeOffset EndsAt, List<SlotStaff> Staff);

    private sealed record SlotStaff(Guid StaffId, string DisplayName);

    private sealed record Day(List<Slot> Slots, int DurationMinutes);

    [Fact]
    public async Task Availability_for_two_treatments_fits_the_whole_visit_and_lists_who_does_both()
    {
        var (sara, _, cut, colour, day) = await ArrangeAsync();
        using var anonymous = AnonymousClient;

        var response = await anonymous.GetAsync(
            $"/api/public/availability?serviceId={cut}&additionalServiceIds={colour}&date={day:yyyy-MM-dd}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var result = await ReadAsync<Day>(response);
        Assert.Equal(120, result.DurationMinutes);
        // Last start that still ends by 17:00 is 15:00.
        Assert.Equal(Salon(day, 15), result.Slots.Max(slot => slot.StartsAt));
        Assert.All(result.Slots, slot => Assert.Equal(TimeSpan.FromHours(2), slot.EndsAt - slot.StartsAt));
        // Only Sara can do both.
        Assert.All(result.Slots, slot => Assert.Equal([sara], slot.Staff.Select(member => member.StaffId)));
    }

    [Fact]
    public async Task Two_treatments_book_as_one_visit_with_one_professional_when_someone_does_both()
    {
        var (sara, _, cut, colour, day) = await ArrangeAsync();
        using var customer = await CustomerAsync();

        var response = await BookAsync(customer, new { serviceId = cut, additionalServiceIds = new[] { colour }, startsAt = Salon(day, 10) }, "visit-1");

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var confirmation = await ReadAsync<Confirmation>(response);
        Assert.Equal("Signature Cut + Root Colour", confirmation.ServiceName);
        Assert.Equal(270m, confirmation.Price);
        Assert.Equal(Salon(day, 12), confirmation.EndsAt);
        Assert.Equal("Sara Stylist", confirmation.StaffDisplayName);
        Assert.Equal(2, confirmation.Services!.Count);

        await using var db = Factory.Database.CreateContext();
        var stored = await db.Appointments.Include(row => row.Services).SingleAsync(row => row.Id == confirmation.AppointmentId);
        Assert.All(stored.Services, line => Assert.Equal(sara, line.StaffId));
        Assert.Equal(AppointmentSource.Online, stored.Source);
    }

    [Fact]
    public async Task A_visit_is_refused_with_an_offer_with_a_repeated_treatment_or_too_many_treatments()
    {
        var (_, _, cut, colour, day) = await ArrangeAsync();
        using var customer = await CustomerAsync();

        var withOffer = await BookAsync(customer, new { serviceId = cut, additionalServiceIds = new[] { colour }, campaignOfferId = Guid.NewGuid(), startsAt = Salon(day, 10) }, "visit-2");
        var repeated = await BookAsync(customer, new { serviceId = cut, additionalServiceIds = new[] { cut }, startsAt = Salon(day, 10) }, "visit-3");
        var tooMany = await BookAsync(customer, new { serviceId = cut, additionalServiceIds = new[] { colour, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid() }, startsAt = Salon(day, 10) }, "visit-4");

        Assert.Equal(HttpStatusCode.BadRequest, withOffer.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, repeated.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, tooMany.StatusCode);
    }

    [Fact]
    public async Task Customers_see_reception_bookings_on_the_salon_clock()
    {
        var (sara, _, cut, _, day) = await ArrangeAsync();
        using var customer = await CustomerAsync();
        var customerId = await CustomerIdAsync(customer);

        // Reception sends UTC, as the admin does.
        var create = await Client.PostAsJsonAsync("/api/appointments", new
        {
            customerId,
            startsAt = Salon(day, 15).ToUniversalTime(),
            services = new[] { new { serviceId = cut, staffId = sara } },
        });
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);

        var mine = await customer.GetFromJsonAsync<List<JsonElement>>("/api/customer/appointments", Json);
        var visit = Assert.Single(mine!);
        Assert.Equal($"{day:yyyy-MM-dd}T15:00:00+04:00", visit.GetProperty("startsAt").GetString());
    }

    [Fact]
    public async Task Start_and_complete_record_the_real_times_and_keep_the_booked_ones()
    {
        var (sara, _, cut, _, day) = await ArrangeAsync();
        var created = await Client.PostAsJsonAsync("/api/appointments", new
        {
            walkInCustomerName = "Early Bird",
            startsAt = Salon(day, 14),
            services = new[] { new { serviceId = cut, staffId = sara } },
        });
        var id = (await ReadAsync<AppointmentDto>(created)).Id;

        foreach (var status in new[] { "CheckedIn", "InProgress" })
        {
            Assert.Equal(HttpStatusCode.OK, (await Client.PatchAsJsonAsync($"/api/appointments/{id}/status", new { status })).StatusCode);
        }

        var started = await ReadAsync<AppointmentDto>(await Client.GetAsync($"/api/appointments/{id}"));
        Assert.NotNull(started.ActualStartedAt);
        Assert.Null(started.ActualEndedAt);
        Assert.Equal(Salon(day, 14), started.StartsAt);

        var completed = await ReadAsync<AppointmentDto>(await Client.PatchAsJsonAsync($"/api/appointments/{id}/status", new { status = "Completed" }));
        Assert.NotNull(completed.ActualStartedAt);
        Assert.NotNull(completed.ActualEndedAt);
        Assert.True(completed.ActualEndedAt >= completed.ActualStartedAt);
        Assert.Equal(Salon(day, 15), completed.EndsAt);

        // The calendar carries them too.
        var calendar = await Client.GetFromJsonAsync<JsonElement>(
            $"/api/calendar?from={Uri.EscapeDataString(Salon(day, 0).ToString("O"))}&to={Uri.EscapeDataString(Salon(day.AddDays(1), 0).ToString("O"))}", Json);
        var onGrid = calendar.GetProperty("appointments").EnumerateArray().Single(row => row.GetProperty("id").GetGuid() == id);
        Assert.Equal(JsonValueKind.String, onGrid.GetProperty("actualEndedAt").ValueKind);
    }

    [Fact]
    public async Task Past_visits_nobody_closed_are_listed_for_the_front_desk_and_the_owner()
    {
        var (sara, _, cut, _, _) = await ArrangeAsync();
        await using (var db = Factory.Database.CreateContext())
        {
            var service = await db.Services.SingleAsync(row => row.Id == cut);
            var yesterday = DateTimeOffset.UtcNow.AddDays(-1);
            db.Appointments.Add(new Appointment
            {
                WalkInCustomerName = "Forgotten Visit",
                StartsAt = yesterday,
                EndsAt = yesterday.AddHours(1),
                Status = AppointmentStatus.Confirmed,
                Source = AppointmentSource.Reception,
                Services = { new AppointmentService { ServiceId = cut, StaffId = sara, ServiceNameSnapshot = service.Name, DurationMinutes = 60, UnitPrice = 120m } },
            });
            await db.SaveChangesAsync();
        }

        var floor = await Client.GetFromJsonAsync<JsonElement>("/api/dashboard/receptionist", Json);
        var needs = floor.GetProperty("alerts").GetProperty("needsStatus");
        Assert.Equal("Forgotten Visit", Assert.Single(needs.EnumerateArray()).GetProperty("customerName").GetString());

        var owner = await Client.GetFromJsonAsync<JsonElement>("/api/dashboard/owner", Json);
        Assert.Contains(
            owner.GetProperty("actions").EnumerateArray(),
            action => action.GetProperty("message").GetString()!.Contains("still needs a status"));
    }

    private async Task<Guid> CustomerIdAsync(HttpClient customer)
    {
        var me = await customer.GetFromJsonAsync<JsonElement>("/api/customer/me", Json);
        return me.GetProperty("id").GetGuid();
    }
}
