using DeBliss.Application.Billing;
using DeBliss.Application.Common.Exceptions;
using DeBliss.Application.Common.Interfaces;
using DeBliss.Application.Customers.Ports;
using DeBliss.Application.Scheduling.Dtos;
using DeBliss.Application.Scheduling.Ports;
using DeBliss.Application.ServiceCatalogue.Ports;
using DeBliss.Application.ServiceCatalogue.Dtos;
using DeBliss.Application.Settings.Ports;
using DeBliss.Application.Staffing;
using DeBliss.Application.Staffing.Ports;
using DeBliss.Domain.Scheduling;
using DeBliss.Domain.Settings;
using System.Security.Cryptography;
using System.Text;
namespace DeBliss.Application.Scheduling;

public interface ICustomerBookingService
{
    /// <summary>
    /// Books one service for the signed-in customer. The idempotency key makes
    /// the operation replay-safe; "any available" (no staff preference) is
    /// resolved by the server from the same eligibility rules that would
    /// validate an explicit choice.
    /// </summary>
    Task<CustomerBookingConfirmationDto> BookAsync(
        Guid customerId,
        CustomerBookingRequest request,
        string? idempotencyKey,
        CancellationToken cancellationToken = default);

    /// <summary>The customer's own appointments, newest first.</summary>
    Task<IReadOnlyList<CustomerAppointmentDto>> GetMyAppointmentsAsync(Guid customerId, CancellationToken cancellationToken = default);
}

/// <summary>
/// The customer booking use case. Identity arrives from the token's customer
/// claim, never from the payload. Everything the front desk validates before
/// booking is revalidated here through the very same
/// <see cref="IAppointmentService.CreateAsync"/> path — active service, staff
/// assignment, snapshots, the availability gate — so an online booking can
/// never succeed where a reception booking would have been refused. The whole
/// sequence runs inside one serializable transaction: the idempotency claim is
/// written first (taking the write lock), availability is re-established
/// inside that transaction, and claim, appointment and reminders commit
/// together — so two simultaneous bookings for the same staff member serialize
/// and the loser is told the slot is gone.
/// </summary>
public sealed class CustomerBookingService(
    IAppointmentService appointments,
    IStaffAvailabilityService availability,
    IStaffRepository staff,
    IServiceRepository services,
    ICustomerRepository customers,
    IBookingClaimRepository claims,
    IUnitOfWork unitOfWork,
    ISalonSettingsRepository salonSettings,
    Marketing.IPublicCampaignService offers,
    ISalonTimeZone salonTimeZone) : ICustomerBookingService
{
    // Times go out on the salon clock (+04:00) whatever offset they were stored
    // with: reception bookings are saved in UTC, and the website and app show
    // the wall-clock part of the time they are given.
    private DateTimeOffset SalonTime(DateTimeOffset value) => TimeZoneInfo.ConvertTime(value, salonTimeZone.Zone);

    public const int IdempotencyKeyMaxLength = 100;

    public async Task<CustomerBookingConfirmationDto> BookAsync(
        Guid customerId,
        CustomerBookingRequest request,
        string? idempotencyKey,
        CancellationToken cancellationToken = default)
    {
        var errors = new ValidationErrorBuilder();

        var key = idempotencyKey?.Trim();

        if (string.IsNullOrEmpty(key))
        {
            errors.Add("idempotencyKey", "Include an Idempotency-Key header so a repeated request cannot double-book.");
        }
        else if (key.Length > IdempotencyKeyMaxLength)
        {
            errors.Add("idempotencyKey", $"The idempotency key must be {IdempotencyKeyMaxLength} characters or fewer.");
        }

        if (request.ServiceId == Guid.Empty)
        {
            errors.Add("serviceId", "Choose a service.");
        }

        if (request.StartsAt is null)
        {
            errors.Add("startsAt", "Choose a start time.");
        }

        errors.ThrowIfInvalid();

        // The VAT figure the customer confirms must be the figure the checkout
        // would charge, so it comes from the salon settings through the same
        // TaxMath the invoice module uses — never from the catalogue price.
        var settings = await salonSettings.GetAsync(cancellationToken) ?? DefaultTaxSettings();

        var isOffer = request.CampaignOfferId is not null;

        if (isOffer && request.AdditionalServiceIds is { Count: > 0 })
        {
            throw new ValidationFailedException(new Dictionary<string, string[]>(StringComparer.Ordinal)
            {
                ["additionalServiceIds"] = ["An offer is booked on its own. Book other treatments separately."]
            });
        }

        var chosen = await OnlineBookingServices.LoadAsync(
            services, request.ServiceId, request.AdditionalServiceIds, cancellationToken, firstIsOffer: isOffer);
        var service = chosen[0];

        var start = request.StartsAt!.Value;

        if (request.CampaignOfferId is { } offerId)
        {
            return await BookOfferAsync(customerId, offerId, service.Id, request.StaffId, start, key!, settings, cancellationToken);
        }

        var lines = chosen.Count == 1
            ? [new AppointmentServiceLineInput(
                service.Id,
                await ResolveStaffAsync(service.Id, request.StaffId, start, service.DurationMinutes, cancellationToken))]
            : await ResolveStaffForVisitAsync(chosen, request.StaffId, start, cancellationToken);
        var requestHash = HashRequest(customerId, lines, start);

        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);

        if (await claims.FindAsync(customerId, key!, cancellationToken) is { } existing)
        {
            return await ReplayAsync(existing, requestHash, settings, cancellationToken);
        }

        // Inside the serializable transaction this either takes the claim or
        // loses to a concurrent identical-key request, whose outcome is then
        // replayed — never a second booking.
        if (await claims.TryAddAsync(new BookingClaim
            {
                Id = Guid.NewGuid(),
                CustomerId = customerId,
                IdempotencyKey = key!,
                RequestHash = requestHash,
            }, cancellationToken) is { } winner)
        {
            return await ReplayAsync(winner, requestHash, settings, cancellationToken);
        }

        var booked = await appointments.CreateAsync(
            new SaveAppointmentRequest(
                customerId,
                WalkInCustomerName: null,
                WalkInCustomerPhone: null,
                start,
                lines,
                Notes: null),
            cancellationToken,
            AppointmentSource.Online);

        await claims.LinkAppointmentAsync(customerId, key!, booked.Id, cancellationToken);

        await transaction.CommitAsync(cancellationToken);

        return MapConfirmation(booked, settings) with { StartsAt = SalonTime(booked.StartsAt), EndsAt = SalonTime(booked.EndsAt) };
    }

    /// <summary>
    /// An offer booking: the same claim → validate → create → link sequence
    /// inside one serializable transaction, with the offer gate (status,
    /// quotas, day/time window, eligible staff) evaluated inside it so the
    /// slot counts it reads cannot be overtaken by a simultaneous booking.
    /// The appointment is the ordinary one, carrying the offer reference and
    /// the agreed price and terms.
    /// </summary>
    private async Task<CustomerBookingConfirmationDto> BookOfferAsync(
        Guid customerId,
        Guid offerId,
        Guid serviceId,
        Guid? requestedStaffId,
        DateTimeOffset start,
        string key,
        SalonSettings settings,
        CancellationToken cancellationToken)
    {
        var requestHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
            $"{customerId}|{serviceId}|{requestedStaffId}|{start.UtcTicks}|offer:{offerId}")));

        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);

        if (await claims.FindAsync(customerId, key, cancellationToken) is { } existing)
        {
            return await ReplayAsync(existing, requestHash, settings, cancellationToken);
        }

        if (await claims.TryAddAsync(new BookingClaim
            {
                Id = Guid.NewGuid(),
                CustomerId = customerId,
                IdempotencyKey = key,
                RequestHash = requestHash,
            }, cancellationToken) is { } winner)
        {
            return await ReplayAsync(winner, requestHash, settings, cancellationToken);
        }

        var (terms, staffId) = await offers.AuthorizeBookingAsync(offerId, serviceId, requestedStaffId, start, cancellationToken);

        var booked = await appointments.CreateAsync(
            new SaveAppointmentRequest(
                customerId,
                WalkInCustomerName: null,
                WalkInCustomerPhone: null,
                start,
                [new AppointmentServiceLineInput(serviceId, staffId)],
                Notes: null),
            cancellationToken,
            AppointmentSource.Online,
            terms);

        await claims.LinkAppointmentAsync(customerId, key, booked.Id, cancellationToken);

        await transaction.CommitAsync(cancellationToken);

        return MapConfirmation(booked, settings) with { StartsAt = SalonTime(booked.StartsAt), EndsAt = SalonTime(booked.EndsAt) };
    }

    public async Task<IReadOnlyList<CustomerAppointmentDto>> GetMyAppointmentsAsync(
        Guid customerId,
        CancellationToken cancellationToken = default)
    {
        var settings = await salonSettings.GetAsync(cancellationToken) ?? DefaultTaxSettings();
        var history = await customers.ListAppointmentsAsync(customerId, cancellationToken);

        return [.. history.Select(appointment => MapHistory(appointment, settings) with
        {
            StartsAt = SalonTime(appointment.StartsAt),
            EndsAt = SalonTime(appointment.EndsAt),
        })];
    }

    /// <summary>
    /// An explicit preference must name a real member — assignment, working
    /// hours and the availability gate are enforced downstream by the shared
    /// booking validation. With no preference, the server picks the first
    /// member the existing engine says is genuinely available for the window.
    /// </summary>
    private async Task<Guid> ResolveStaffAsync(
        Guid serviceId,
        Guid? requestedStaffId,
        DateTimeOffset start,
        int durationMinutes,
        CancellationToken cancellationToken)
    {
        if (requestedStaffId is { } requested)
        {
            _ = await staff.GetByIdAsync(requested, cancellationToken)
                ?? throw new NotFoundException($"Staff member '{requested}' was not found.");

            return requested;
        }

        var end = start.AddMinutes(durationMinutes);
        var candidates = await availability.GetAvailableStaffAsync(serviceId, start, end, cancellationToken);

        return candidates.FirstOrDefault()?.Id
            ?? throw new ConflictException("No staff member is available at the selected time.");
    }

    /// <summary>
    /// Several services back to back: each needs someone free for the whole
    /// visit (how the salon's bookings are checked). The chosen professional
    /// does every service they offer; otherwise whoever already does an earlier
    /// service, then anyone available.
    /// </summary>
    private async Task<List<AppointmentServiceLineInput>> ResolveStaffForVisitAsync(
        IReadOnlyList<Domain.Services.Service> chosen,
        Guid? requestedStaffId,
        DateTimeOffset start,
        CancellationToken cancellationToken)
    {
        if (requestedStaffId is { } requested)
        {
            _ = await staff.GetByIdAsync(requested, cancellationToken)
                ?? throw new NotFoundException($"Staff member '{requested}' was not found.");
        }

        var end = start.AddMinutes(chosen.Sum(service => service.DurationMinutes));
        var candidatesByService = new List<IReadOnlyList<StaffOptionDto>>(chosen.Count);

        foreach (var service in chosen)
        {
            candidatesByService.Add(await availability.GetAvailableStaffAsync(service.Id, start, end, cancellationToken));
        }

        // One person for the whole visit when someone can do every treatment:
        // otherwise each professional on it is held for the full visit.
        var doesEverything = candidatesByService
            .Skip(1)
            .Aggregate(
                candidatesByService[0].Select(member => member.Id),
                (common, next) => common.Intersect(next.Select(member => member.Id)))
            .ToList();
        var preferred = requestedStaffId is { } wanted && doesEverything.Contains(wanted)
            ? wanted
            : doesEverything.Cast<Guid?>().FirstOrDefault();

        var lines = new List<AppointmentServiceLineInput>(chosen.Count);

        foreach (var (service, candidates) in chosen.Zip(candidatesByService))
        {
            var pick = candidates.FirstOrDefault(member => member.Id == (requestedStaffId ?? preferred))
                ?? candidates.FirstOrDefault(member => member.Id == preferred)
                ?? candidates.FirstOrDefault(member => lines.Any(line => line.StaffId == member.Id))
                ?? candidates.FirstOrDefault()
                ?? throw new ConflictException($"Nobody is free for {service.Name} at the selected time. Please choose another time.");

            lines.Add(new AppointmentServiceLineInput(service.Id, pick.Id));
        }

        return lines;
    }

    private async Task<CustomerBookingConfirmationDto> ReplayAsync(
        BookingClaim claim,
        string requestHash,
        SalonSettings settings,
        CancellationToken cancellationToken)
    {
        if (claim.RequestHash != requestHash)
        {
            throw new ConflictException(
                "This idempotency key was already used for a different booking request. Use a fresh key.");
        }

        if (claim.AppointmentId is not { } appointmentId)
        {
            throw new ConflictException("This idempotency key is still being processed. Retry shortly.");
        }

        var appointment = await appointments.GetAsync(appointmentId, cancellationToken);

        return MapConfirmation(appointment, settings) with { StartsAt = SalonTime(appointment.StartsAt), EndsAt = SalonTime(appointment.EndsAt) };
    }

    // A single-service request hashes exactly as before, so a retry spanning a
    // release still replays instead of failing.
    private static string HashRequest(Guid customerId, IReadOnlyList<AppointmentServiceLineInput> lines, DateTimeOffset start) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
            $"{customerId}|{string.Join("+", lines.Select(line => line.ServiceId))}|{string.Join("+", lines.Select(line => line.StaffId))}|{start.UtcTicks}")));

    private static CustomerBookingConfirmationDto MapConfirmation(AppointmentDto appointment, SalonSettings settings)
    {
        var lines = appointment.Services;
        var net = lines.Sum(line => line.UnitPrice);
        var tax = TaxMath.Compute(net, settings.TaxRate, settings.PricesIncludeTax);
        var staffNames = lines
            .Select(line => DisplayName(line.StaffFirstName, line.StaffLastName))
            .Distinct()
            .ToList();

        return new CustomerBookingConfirmationDto(
            appointment.Id,
            string.Join(" + ", lines.Select(line => line.ServiceName)),
            appointment.StartsAt,
            appointment.EndsAt,
            appointment.Status,
            string.Join(" & ", staffNames),
            net,
            settings.TaxRate,
            settings.PricesIncludeTax,
            tax,
            settings.PricesIncludeTax ? net : net + tax,
            appointment.Source,
            appointment.OfferTitle,
            [.. lines.Select(line => new CustomerAppointmentServiceDto(
                line.ServiceName,
                line.DurationMinutes,
                line.UnitPrice,
                DisplayName(line.StaffFirstName, line.StaffLastName)))]);
    }

    private static CustomerAppointmentDto MapHistory(
        Domain.Scheduling.Appointment appointment,
        SalonSettings settings)
    {
        var lines = appointment.Services.OrderBy(line => line.SortOrder).ToList();
        var net = lines.Sum(line => line.UnitPrice);
        var tax = TaxMath.Compute(net, settings.TaxRate, settings.PricesIncludeTax);

        return new CustomerAppointmentDto(
            appointment.Id,
            appointment.StartsAt,
            appointment.EndsAt,
            appointment.Status.ToString(),
            [.. lines.Select(line => new CustomerAppointmentServiceDto(
                line.ServiceNameSnapshot,
                line.DurationMinutes,
                line.UnitPrice,
                line.Staff is null ? null : DisplayName(line.Staff.FirstName, line.Staff.LastName)))],
            net,
            settings.TaxRate,
            settings.PricesIncludeTax,
            tax,
            settings.PricesIncludeTax ? net : net + tax,
            lines.Sum(line => line.DurationMinutes),
            appointment.OfferTitleSnapshot);
    }

    /// <summary>
    /// The same defaults the settings migration seeds — the caller-supplied
    /// fallback the settings port documents — so a database configured later
    /// still quotes the salon's standard rate, exactly like the checkout does.
    /// </summary>
    private static SalonSettings DefaultTaxSettings() => new()
    {
        Id = SalonSettings.SingletonId,
        TaxRate = 5m,
        PricesIncludeTax = false
    };

    private static string DisplayName(string firstName, string lastName)
    {
        var name = $"{firstName} {lastName}".Trim();

        return name.Length == 0 ? "Your therapist" : name;
    }
}
