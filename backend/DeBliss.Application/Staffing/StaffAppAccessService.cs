using System.Net.Mail;
using DeBliss.Application.Common.Exceptions;
using DeBliss.Application.Common.Interfaces;
using DeBliss.Application.Identity;
using DeBliss.Application.Identity.Ports;
using DeBliss.Application.Staffing.Ports;
using DeBliss.Domain.Identity;
using DeBliss.Domain.Staffing;

namespace DeBliss.Application.Staffing;

/// <summary>Whether a staff member can sign in to the staff app, and with which email.</summary>
public sealed record StaffAppAccessDto(
    bool HasLogin,
    bool IsEnabled,
    string? Email,
    DateTimeOffset? LastLoginAt);

/// <summary>The sign-in email and a temporary password the owner hands over.</summary>
public sealed record SaveStaffAppAccessRequest(string? Email, string? Password);

public sealed record ChangeStaffPasswordRequest(string? CurrentPassword, string? NewPassword);

public interface IStaffAppAccessService
{
    Task<StaffAppAccessDto> GetAsync(Guid staffId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Creates the member's staff-app login, or resets its email and password and
    /// switches it back on. A reset signs out every phone using the old password.
    /// </summary>
    Task<StaffAppAccessDto> SaveAsync(
        Guid staffId, SaveStaffAppAccessRequest request, CancellationToken cancellationToken = default);

    /// <summary>Switches the login off and signs out every phone. The account is kept.</summary>
    Task<StaffAppAccessDto> DisableAsync(Guid staffId, CancellationToken cancellationToken = default);

    /// <summary>
    /// The signed-in member's own password change. Every existing sign-in ends,
    /// so the app signs in again with the new password.
    /// </summary>
    Task ChangeOwnPasswordAsync(
        Guid userId, ChangeStaffPasswordRequest request, CancellationToken cancellationToken = default);
}

/// <summary>
/// The owner's control over who can use the staff app. Only STAFF logins are
/// managed here: a staff record linked to an owner or reception account is
/// refused, so this can never take over a more powerful login.
/// </summary>
public sealed class StaffAppAccessService(
    IStaffRepository staff,
    IUserRepository users,
    IUnitOfWork unitOfWork,
    TimeProvider clock) : IStaffAppAccessService
{
    private const int PasswordMinLength = 8;
    private const int PasswordMaxLength = 200;

    public async Task<StaffAppAccessDto> GetAsync(Guid staffId, CancellationToken cancellationToken = default)
    {
        var member = await LoadAsync(staffId, cancellationToken);

        return Map(await LoadUserAsync(member, cancellationToken));
    }

    public async Task<StaffAppAccessDto> SaveAsync(
        Guid staffId,
        SaveStaffAppAccessRequest request,
        CancellationToken cancellationToken = default)
    {
        var errors = new ValidationErrorBuilder();
        var email = request.Email?.Trim().ToLowerInvariant() ?? string.Empty;

        if (email.Length == 0)
        {
            errors.Add("email", "Enter the email they will sign in with.");
        }
        else if (email.Length > StaffingLimits.EmailMaxLength
            || !MailAddress.TryCreate(email, out var parsed)
            || parsed.Address != email)
        {
            errors.Add("email", "Enter a valid email address.");
        }

        ValidatePassword(request.Password, "password", errors);
        errors.ThrowIfInvalid();

        var member = await LoadAsync(staffId, cancellationToken);

        if (!member.IsActive)
        {
            throw new ConflictException("Activate this team member before giving them app access.");
        }

        var user = await LoadUserAsync(member, cancellationToken);

        if (user is not null)
        {
            await EnsureStaffOnlyAsync(user, cancellationToken);
        }

        if (await users.IsEmailTakenAsync(email, user?.Id, cancellationToken))
        {
            throw FieldError("email", "Another account already uses this email.");
        }

        if (user is null)
        {
            user = new User { Id = Guid.NewGuid() };
            user.UserRoles.Add(new UserRole
            {
                Role = await users.GetOrAddRoleAsync(
                    RoleNames.Staff, "Service provider — limited workspace.", cancellationToken),
                AssignedAt = clock.GetUtcNow()
            });
            users.Add(user);
            member.UserId = user.Id;
        }

        user.FirstName = member.FirstName;
        user.LastName = member.LastName;
        user.Email = email;
        user.PasswordHash = AuthService.HashPassword(request.Password!);
        user.SecurityStamp = VerificationSecrets.NewSecurityStamp();
        user.IsActive = true;

        await unitOfWork.SaveChangesAsync(cancellationToken);

        return Map(user);
    }

    public async Task<StaffAppAccessDto> DisableAsync(Guid staffId, CancellationToken cancellationToken = default)
    {
        var member = await LoadAsync(staffId, cancellationToken);
        var user = await LoadUserAsync(member, cancellationToken);

        if (user is null)
        {
            return Map(null);
        }

        await EnsureStaffOnlyAsync(user, cancellationToken);

        user.IsActive = false;
        user.SecurityStamp = VerificationSecrets.NewSecurityStamp();

        await unitOfWork.SaveChangesAsync(cancellationToken);

        return Map(user);
    }

    public async Task ChangeOwnPasswordAsync(
        Guid userId,
        ChangeStaffPasswordRequest request,
        CancellationToken cancellationToken = default)
    {
        var errors = new ValidationErrorBuilder();
        ValidatePassword(request.NewPassword, "newPassword", errors);
        errors.ThrowIfInvalid();

        var user = await users.GetTrackedAsync(userId, cancellationToken)
            ?? throw new NotFoundException("Your account was not found.");

        await EnsureStaffOnlyAsync(user, cancellationToken);

        if (!AuthService.VerifyPassword(user.PasswordHash, request.CurrentPassword))
        {
            throw FieldError("currentPassword", "Your current password is incorrect.");
        }

        user.PasswordHash = AuthService.HashPassword(request.NewPassword!);
        user.SecurityStamp = VerificationSecrets.NewSecurityStamp();

        await unitOfWork.SaveChangesAsync(cancellationToken);
    }

    private static ValidationFailedException FieldError(string field, string message) =>
        new(new Dictionary<string, string[]>(StringComparer.Ordinal) { [field] = [message] });

    private static void ValidatePassword(string? password, string field, ValidationErrorBuilder errors)
    {
        if (password is null || password.Length < PasswordMinLength)
        {
            errors.Add(field, $"Use at least {PasswordMinLength} characters.");
        }
        else if (password.Length > PasswordMaxLength)
        {
            errors.Add(field, $"Use {PasswordMaxLength} characters or fewer.");
        }
    }

    private async Task EnsureStaffOnlyAsync(User user, CancellationToken cancellationToken)
    {
        var account = await users.FindByIdAsync(user.Id, cancellationToken);

        if (account is null || account.RoleNames.Any(role => role != RoleNames.Staff))
        {
            throw new ConflictException(
                "This person signs in with an owner or reception account, which cannot be changed here.");
        }
    }

    private async Task<Staff> LoadAsync(Guid staffId, CancellationToken cancellationToken) =>
        await staff.GetByIdAsync(staffId, cancellationToken)
            ?? throw new NotFoundException($"Staff member '{staffId}' was not found.");

    private async Task<User?> LoadUserAsync(Staff member, CancellationToken cancellationToken) =>
        member.UserId is { } userId ? await users.GetTrackedAsync(userId, cancellationToken) : null;

    private static StaffAppAccessDto Map(User? user) => user is null
        ? new StaffAppAccessDto(false, false, null, null)
        : new StaffAppAccessDto(true, user.IsActive, user.Email, user.LastLoginAt);
}
