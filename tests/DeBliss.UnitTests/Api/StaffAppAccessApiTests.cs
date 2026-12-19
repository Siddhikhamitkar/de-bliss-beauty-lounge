using System.Net;
using System.Net.Http.Json;
using DeBliss.Api.Controllers;
using DeBliss.Application.Identity;
using DeBliss.Application.Staffing;
using DeBliss.Application.Staffing.Dtos;
using DeBliss.Domain.Scheduling;
using Microsoft.EntityFrameworkCore;

namespace DeBliss.UnitTests.Api;

/// <summary>
/// Staff-app logins end to end: the owner creates, resets and switches them off,
/// a deactivated member loses access at once, the app stays signed in, and staff
/// can start, finish and annotate only their own visits.
/// </summary>
public sealed class StaffAppAccessApiTests : ApiTestBase
{
    private const string Email = "mona@debliss.test";
    private const string Password = "Temp#Pass123";
    private const string NewPassword = "Better#Pass456";

    public StaffAppAccessApiTests()
    {
        StaffId = Factory.SeedStaffAsync("Mona", "Salem", jobTitle: "Stylist").GetAwaiter().GetResult();
    }

    private Guid StaffId { get; }

    private string AccessUrl => $"/api/staff/{StaffId}/app-access";

    private async Task GiveAccessAsync(string password = Password) =>
        Assert.Equal(
            HttpStatusCode.OK,
            (await Client.PutAsJsonAsync(AccessUrl, new { email = Email, password })).StatusCode);

    private async Task<HttpClient> SignInAsync(string password = Password)
    {
        var client = AnonymousClient;
        await AuthenticateAsync(client, Email, password);
        return client;
    }

    private async Task<HttpStatusCode> LoginStatusAsync(string password = Password)
    {
        using var client = AnonymousClient;
        return (await client.PostAsJsonAsync("/api/auth/login", new { email = Email, password })).StatusCode;
    }

    private Task SetActiveAsync(bool isActive) =>
        Client.PatchAsJsonAsync($"/api/staff/{StaffId}/status", new { isActive });

    [Fact]
    public async Task The_owner_gives_a_team_member_a_working_login()
    {
        // The STAFF role is not seeded here: a live database may not have it yet.
        Assert.False((await ReadAsync<StaffAppAccessDto>(await Client.GetAsync(AccessUrl))).HasLogin);

        await GiveAccessAsync();

        using var app = await SignInAsync();
        var profile = await ReadAsync<StaffMobileProfileDto>(await app.GetAsync("/api/staff/me"));
        Assert.Equal(StaffId, profile.StaffId);
        Assert.Equal(HttpStatusCode.Forbidden, (await app.GetAsync("/api/customers")).StatusCode);

        var access = await ReadAsync<StaffAppAccessDto>(await Client.GetAsync(AccessUrl));
        Assert.True(access is { HasLogin: true, IsEnabled: true, Email: Email });
        Assert.NotNull(access.LastLoginAt);
    }

    [Fact]
    public async Task Only_the_owner_manages_logins()
    {
        await GiveAccessAsync();
        using var staff = await SignInAsync();

        Assert.Equal(HttpStatusCode.Forbidden, (await staff.GetAsync(AccessUrl)).StatusCode);

        await Factory.SeedUserAsync("desk@debliss.test", Password, RoleNames.Receptionist, "Rita", "Desk");
        using var desk = AnonymousClient;
        await AuthenticateAsync(desk, "desk@debliss.test", Password);

        Assert.Equal(
            HttpStatusCode.Forbidden,
            (await desk.PutAsJsonAsync(AccessUrl, new { email = Email, password = NewPassword })).StatusCode);
    }

    [Fact]
    public async Task Bad_details_and_used_emails_are_refused()
    {
        var invalid = await Client.PutAsJsonAsync(AccessUrl, new { email = "nope", password = "short" });
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        var errors = (await ReadAsync<ValidationProblem>(invalid)).Errors;
        Assert.Contains("email", errors.Keys);
        Assert.Contains("password", errors.Keys);

        await Factory.SeedUserAsync("taken@debliss.test", Password, RoleNames.Receptionist);
        var taken = await Client.PutAsJsonAsync(AccessUrl, new { email = "Taken@debliss.test", password = Password });
        Assert.Contains("email", (await ReadAsync<ValidationProblem>(taken)).Errors.Keys);
    }

    [Fact]
    public async Task An_owner_or_reception_account_is_never_changed_from_here()
    {
        var linked = await Factory.SeedStaffAsync("Rita", "Desk");
        await Factory.SeedUserAsync(
            "rita@debliss.test", Password, RoleNames.Receptionist, "Rita", "Desk", linkedStaffId: linked);

        var url = $"/api/staff/{linked}/app-access";
        Assert.Equal(
            HttpStatusCode.Conflict,
            (await Client.PutAsJsonAsync(url, new { email = "rita@debliss.test", password = NewPassword })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Client.DeleteAsync(url)).StatusCode);
    }

    [Fact]
    public async Task Deactivating_a_team_member_ends_their_access_at_once()
    {
        await GiveAccessAsync();
        using var app = await SignInAsync();
        var session = await ReadAsync<AppSessionStartedDto>(await app.PostAsync("/api/auth/app-sessions", null));

        await SetActiveAsync(false);

        Assert.Equal(HttpStatusCode.Unauthorized, (await app.GetAsync("/api/staff/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, await LoginStatusAsync());

        using var anonymous = AnonymousClient;
        Assert.Equal(
            HttpStatusCode.Unauthorized,
            (await anonymous.PostAsJsonAsync(
                "/api/auth/app-sessions/refresh", new { refreshToken = session.RefreshToken })).StatusCode);

        Assert.Equal(
            HttpStatusCode.Conflict,
            (await Client.PutAsJsonAsync(AccessUrl, new { email = Email, password = Password })).StatusCode);

        await SetActiveAsync(true);
        Assert.Equal(HttpStatusCode.OK, await LoginStatusAsync());
    }

    [Fact]
    public async Task Deactivating_a_receptionist_s_staff_record_keeps_their_admin_access()
    {
        var linked = await Factory.SeedStaffAsync("Rita", "Desk");
        await Factory.SeedUserAsync(
            "rita@debliss.test", Password, RoleNames.Receptionist, "Rita", "Desk", linkedStaffId: linked);
        using var desk = AnonymousClient;
        await AuthenticateAsync(desk, "rita@debliss.test", Password);
        Assert.Equal(HttpStatusCode.OK, (await desk.GetAsync("/api/staff/me")).StatusCode);

        await Client.PatchAsJsonAsync($"/api/staff/{linked}/status", new { isActive = false });

        Assert.Equal(HttpStatusCode.Forbidden, (await desk.GetAsync("/api/staff/me")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await desk.GetAsync("/api/staff")).StatusCode);
    }

    [Fact]
    public async Task Switching_a_login_off_or_resetting_it_signs_the_phone_out()
    {
        await GiveAccessAsync();
        using var first = await SignInAsync();
        await GiveAccessAsync(NewPassword);

        Assert.Equal(HttpStatusCode.Unauthorized, (await first.GetAsync("/api/staff/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, await LoginStatusAsync());

        using var second = await SignInAsync(NewPassword);
        var off = await ReadAsync<StaffAppAccessDto>(await Client.DeleteAsync(AccessUrl));

        Assert.True(off is { HasLogin: true, IsEnabled: false });
        Assert.Equal(HttpStatusCode.Unauthorized, (await second.GetAsync("/api/staff/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, await LoginStatusAsync(NewPassword));
    }

    [Fact]
    public async Task The_staff_app_stays_signed_in_with_a_refresh_token()
    {
        await GiveAccessAsync();
        using var app = await SignInAsync();
        var started = await ReadAsync<AppSessionStartedDto>(await app.PostAsync("/api/auth/app-sessions", null));

        using var anonymous = AnonymousClient;
        var renewed = await ReadAsync<AppSessionRenewedDto>(await anonymous.PostAsJsonAsync(
            "/api/auth/app-sessions/refresh", new { refreshToken = started.RefreshToken }));

        Assert.Equal(StaffId, renewed.User.StaffId);
        using var later = AnonymousClient;
        later.DefaultRequestHeaders.Authorization = new("Bearer", renewed.AccessToken);
        Assert.Equal(HttpStatusCode.OK, (await later.GetAsync("/api/staff/me")).StatusCode);
    }

    [Fact]
    public async Task A_team_member_changes_their_own_password()
    {
        await GiveAccessAsync();
        using var app = await SignInAsync();

        var wrong = await app.PostAsJsonAsync(
            "/api/staff/me/password", new { currentPassword = "Wrong#Pass999", newPassword = NewPassword });
        Assert.Contains("currentPassword", (await ReadAsync<ValidationProblem>(wrong)).Errors.Keys);

        Assert.Equal(
            HttpStatusCode.NoContent,
            (await app.PostAsJsonAsync(
                "/api/staff/me/password", new { currentPassword = Password, newPassword = NewPassword })).StatusCode);

        Assert.Equal(HttpStatusCode.Unauthorized, await LoginStatusAsync());
        Assert.Equal(HttpStatusCode.OK, await LoginStatusAsync(NewPassword));
    }

    [Fact]
    public async Task A_closed_day_can_be_reopened_keeping_the_first_check_in()
    {
        await GiveAccessAsync();
        using var app = await SignInAsync();

        Assert.Equal(
            HttpStatusCode.Conflict, (await app.PostAsync("/api/staff/me/attendance/reopen", null)).StatusCode);

        var opened = await ReadAsync<StaffAttendanceDto>(
            await app.PostAsync("/api/staff/me/attendance/check-in", null));
        await app.PostAsync("/api/staff/me/attendance/check-out", null);
        var reopened = await ReadAsync<StaffAttendanceDto>(
            await app.PostAsync("/api/staff/me/attendance/reopen", null));

        Assert.Equal((opened.Id, opened.CheckInAt), (reopened.Id, reopened.CheckInAt));
        Assert.Null(reopened.CheckOutAt);
        Assert.Equal("CheckedIn", reopened.Status);
        Assert.Equal(
            HttpStatusCode.OK, (await app.PostAsync("/api/staff/me/attendance/check-out", null)).StatusCode);
    }

    [Fact]
    public async Task A_team_member_starts_annotates_and_completes_their_own_visit()
    {
        await GiveAccessAsync();
        var id = await SeedVisitAsync(DateTimeOffset.UtcNow.AddMinutes(10), StaffId);
        using var app = await SignInAsync();

        var early = await app.PostAsync($"/api/staff/me/appointments/{id}/complete", null);
        Assert.Equal(HttpStatusCode.Conflict, early.StatusCode);

        var started = await ReadAsync<StaffAppointmentDto>(
            await app.PostAsync($"/api/staff/me/appointments/{id}/start", null));
        Assert.Equal(("InProgress", false, true), (started.Status, started.CanStart, started.CanComplete));

        var noted = await ReadAsync<StaffAppointmentDto>(await app.PostAsJsonAsync(
            $"/api/staff/me/appointments/{id}/note", new { note = "  6.1 + 20 vol, 35 min " }));
        Assert.Equal("6.1 + 20 vol, 35 min", noted.Services[0].Notes);

        var completed = await ReadAsync<StaffAppointmentDto>(
            await app.PostAsync($"/api/staff/me/appointments/{id}/complete", null));
        Assert.Equal(("Completed", false), (completed.Status, completed.CanComplete));

        await using var db = Factory.Database.CreateContext();
        Assert.Equal(
            [AppointmentStatus.CheckedIn, AppointmentStatus.InProgress, AppointmentStatus.Completed],
            (await db.Set<AppointmentStatusHistory>().Where(row => row.AppointmentId == id).ToListAsync())
                .Select(row => row.ToStatus).Order());

        // The owner sees the note on the booking.
        Assert.Contains("6.1 + 20 vol", await (await Client.GetAsync($"/api/appointments/{id}")).Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Other_people_s_shared_and_future_visits_are_protected()
    {
        await GiveAccessAsync();
        var colleague = await Factory.SeedStaffAsync("Ben", "Osei");
        var theirs = await SeedVisitAsync(DateTimeOffset.UtcNow, colleague);
        var shared = await SeedVisitAsync(DateTimeOffset.UtcNow, StaffId, colleague);
        var tomorrow = await SeedVisitAsync(DateTimeOffset.UtcNow.AddDays(1), StaffId);
        using var app = await SignInAsync();

        Task<HttpResponseMessage> Post(Guid id, string action) =>
            app.PostAsJsonAsync($"/api/staff/me/appointments/{id}/{action}", new { note = "x" });

        Assert.Equal(HttpStatusCode.NotFound, (await Post(theirs, "start")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Post(theirs, "note")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Post(tomorrow, "start")).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await Post(shared, "start")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Post(shared, "complete")).StatusCode);
    }

    private async Task<Guid> SeedVisitAsync(DateTimeOffset startsAt, params Guid[] staffIds)
    {
        var customerId = await Factory.SeedCustomerAsync("Nadia", "Haddad");
        var categoryId = await Factory.SeedCategoryAsync($"Hair {Guid.NewGuid():N}");
        var serviceId = await Factory.SeedServiceAsync(categoryId, $"Colour {Guid.NewGuid():N}", 40m);

        return await Factory.SeedCustomerAppointmentAsync(
            customerId,
            startsAt,
            AppointmentStatus.Confirmed,
            [.. staffIds.Select(staffId => (serviceId, staffId, "Colour"))]);
    }
}
