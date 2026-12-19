namespace DeBliss.Application.Settings.Dtos;

/// <summary>
/// The salon's tax configuration as the settings screen and every checkout
/// preview see it: the rate in percent and whether displayed prices already
/// contain it.
/// </summary>
public sealed record TaxSettingsDto(decimal TaxRate, bool PricesIncludeTax);

/// <summary>
/// Body of "save the tax configuration". Owner-only at the API. Both fields are
/// nullable so a missing value comes back as a field-level validation error
/// rather than a silent default.
/// </summary>
public sealed record SaveTaxSettingsRequest(decimal? TaxRate, bool? PricesIncludeTax);

/// <summary>The salon contact details the owner manages.</summary>
public sealed record ContactSettingsDto(string? WhatsAppNumber);

/// <summary>Empty or null WhatsApp number hides the WhatsApp links.</summary>
public sealed record SaveContactSettingsRequest(string? WhatsAppNumber);

/// <summary>
/// What the website and app need to offer contact and time requests:
/// the WhatsApp number (null when not set) and the salon-local window,
/// as HH:mm, in which customers may ask for a time.
/// </summary>
public sealed record PublicSalonContactDto(string? WhatsAppNumber, string RequestWindowStart, string RequestWindowEnd);
