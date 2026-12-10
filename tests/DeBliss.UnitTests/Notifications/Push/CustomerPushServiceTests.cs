using DeBliss.Application.Common.Exceptions;
using DeBliss.Domain.Notifications.Push;
using DeBliss.UnitTests.TestDoubles;
using Microsoft.EntityFrameworkCore;

namespace DeBliss.UnitTests.Notifications.Push;

/// <summary>Device registration and preferences from the customer app.</summary>
public class CustomerPushServiceTests : IDisposable
{
    private readonly PushHarness _h = new();

    public void Dispose() => _h.Dispose();

    [Fact]
    public async Task Preferences_default_to_appointments_only_until_the_customer_opts_in()
    {
        var customer = await CustomerSeed.CustomerAsync(_h.Context, "Lina", "Test");

        var preferences = await _h.Customers.GetPreferencesAsync(customer);

        Assert.False(preferences.Promotions);
        Assert.True(preferences.Appointments);
        Assert.False(preferences.Engagement);
        Assert.False(preferences.HasActiveDevice);
    }

    [Fact]
    public async Task A_customer_counts_as_subscribed_only_with_a_registered_device()
    {
        var customer = await CustomerSeed.CustomerAsync(_h.Context, "Lina", "Test");
        var token = _h.NewToken();

        var registered = await _h.Customers.RegisterDeviceAsync(customer, new(token, "android", "install-0001", "1.0.0"));
        Assert.True(registered.HasActiveDevice);

        // The phone's permission was turned off: the app unregisters, and the customer is no longer subscribed.
        await _h.Customers.UnregisterDeviceAsync(customer, new(token, "PermissionDenied"));

        var after = await _h.Customers.GetPreferencesAsync(customer);
        Assert.False(after.HasActiveDevice);
        var device = await _h.Context.PushDevices.SingleAsync();
        Assert.Equal("PermissionDenied", device.DeactivationReason);
    }

    [Fact]
    public async Task A_customer_can_have_several_phones_and_a_token_follows_the_signed_in_account()
    {
        var first = await CustomerSeed.CustomerAsync(_h.Context, "Lina", "Test");
        var second = await CustomerSeed.CustomerAsync(_h.Context, "Maya", "Test");
        var phoneA = _h.NewToken();
        var phoneB = _h.NewToken();

        await _h.Customers.RegisterDeviceAsync(first, new(phoneA, "ios", null, null));
        await _h.Customers.RegisterDeviceAsync(first, new(phoneB, "android", null, null));
        Assert.Equal(2, await _h.Context.PushDevices.CountAsync(device => device.CustomerId == first && device.IsActive));

        // Phone A is handed to Maya, who signs in on it.
        await _h.Customers.RegisterDeviceAsync(second, new(phoneA, "ios", null, null));

        Assert.Equal(2, await _h.Context.PushDevices.CountAsync());
        Assert.Equal(second, (await _h.Context.PushDevices.SingleAsync(device => device.Token == phoneA)).CustomerId);
    }

    [Fact]
    public async Task A_refreshed_token_on_the_same_install_retires_the_old_one()
    {
        var customer = await CustomerSeed.CustomerAsync(_h.Context, "Lina", "Test");
        var oldToken = _h.NewToken();
        var newToken = _h.NewToken();

        await _h.Customers.RegisterDeviceAsync(customer, new(oldToken, "ios", "install-0001", null));
        await _h.Customers.RegisterDeviceAsync(customer, new(newToken, "ios", "install-0001", null));

        var old = await _h.Context.PushDevices.SingleAsync(device => device.Token == oldToken);
        Assert.False(old.IsActive);
        Assert.Equal("TokenReplaced", old.DeactivationReason);
        Assert.True((await _h.Context.PushDevices.SingleAsync(device => device.Token == newToken)).IsActive);
    }

    [Theory]
    [InlineData("not-a-token", "ios")]
    [InlineData("ExponentPushToken[abc]", "ios")]
    [InlineData("ExponentPushToken[abcdefghijklmn]", "windows")]
    public async Task Invalid_tokens_and_platforms_are_refused(string token, string platform)
    {
        var customer = await CustomerSeed.CustomerAsync(_h.Context, "Lina", "Test");

        await Assert.ThrowsAsync<ValidationFailedException>(() =>
            _h.Customers.RegisterDeviceAsync(customer, new(token, platform, null, null)));
        Assert.Equal(0, await _h.Context.PushDevices.CountAsync());
    }

    [Fact]
    public async Task A_customer_cannot_switch_off_someone_elses_phone()
    {
        var (owner, token) = await _h.SubscriberAsync("Lina");
        var other = await CustomerSeed.CustomerAsync(_h.Context, "Maya", "Test");

        await _h.Customers.UnregisterDeviceAsync(other, new(token, "SignedOut"));

        Assert.True((await _h.Context.PushDevices.SingleAsync(device => device.CustomerId == owner)).IsActive);
    }

    [Fact]
    public async Task Opens_are_recorded_only_for_the_customers_own_delivery_and_only_once()
    {
        var (lina, _) = await _h.SubscriberAsync("Lina");
        var (maya, _) = await _h.SubscriberAsync("Maya");
        await _h.QueueNowAsync();
        await _h.Dispatcher.ProcessDueAsync();
        var linaDelivery = await _h.Context.PushDeliveries.SingleAsync(delivery => delivery.CustomerId == lina);

        await _h.Customers.MarkOpenedAsync(maya, new(linaDelivery.Id));
        Assert.Null((await _h.Context.PushDeliveries.AsNoTracking().SingleAsync(d => d.Id == linaDelivery.Id)).OpenedAt);

        await _h.Customers.MarkOpenedAsync(lina, new(linaDelivery.Id));
        var firstOpen = (await _h.Context.PushDeliveries.AsNoTracking().SingleAsync(d => d.Id == linaDelivery.Id)).OpenedAt;
        Assert.NotNull(firstOpen);

        _h.Clock.Advance(TimeSpan.FromMinutes(5));
        await _h.Customers.MarkOpenedAsync(lina, new(linaDelivery.Id));
        Assert.Equal(firstOpen, (await _h.Context.PushDeliveries.AsNoTracking().SingleAsync(d => d.Id == linaDelivery.Id)).OpenedAt);
    }
}
