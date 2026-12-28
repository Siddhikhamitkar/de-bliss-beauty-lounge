namespace DeBliss.Application.Identity.Ports;

/// <summary>
/// Delivers a one-time code to a mobile number. The Application layer never knows
/// which provider sits behind it: a logging sender in Development, SMS or WhatsApp
/// in production.
/// </summary>
public interface ICustomerOtpSender
{
    /// <param name="phoneNumber">E.164 number.</param>
    /// <param name="code">The code alone. WhatsApp sends it through an approved
    /// template, which cannot carry free text.</param>
    /// <param name="message">The full text, for providers that send free text (SMS).</param>
    Task SendAsync(string phoneNumber, string code, string message, CancellationToken cancellationToken);
}
