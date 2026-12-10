namespace DeBliss.Application.Marketing;

public static class MarketingLimits
{
    public const int NameMaxLength = 200;
    public const int DescriptionMaxLength = 2000;
    public const int ImageUrlMaxLength = 1000;
    public const int TermsMaxLength = 4000;
    public const int MaxOffersPerCampaign = 20;
    public const int MaxReservedSlotsPerOffer = 500;
    public const int MaxDatesPerOffer = 366;
    public const int MaxSlots = 10000;
    public const int MaxNoticeMinutes = 60 * 24 * 30;
}
