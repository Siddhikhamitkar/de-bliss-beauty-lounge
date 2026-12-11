using DeBliss.Application.Notifications.Push;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace DeBliss.Infrastructure.Notifications;

/// <summary>
/// Background loop for push notifications, built like the reminder worker:
/// one DI scope per tick, a failing tick is logged and never stops the host.
/// It does nothing unless <c>Push:DispatchEnabled</c> is true, which keeps a
/// developer's local API from sending to real phones.
/// </summary>
public sealed class PushDispatchWorker(
    IServiceScopeFactory scopeFactory,
    PushOptions options,
    ILogger<PushDispatchWorker> logger) : BackgroundService
{
    private static readonly TimeSpan StartupDelay = TimeSpan.FromSeconds(20);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.DispatchEnabled)
        {
            logger.LogInformation("Push dispatch is off in this environment (Push:DispatchEnabled=false).");
            return;
        }

        var interval = TimeSpan.FromSeconds(Math.Clamp(options.DispatchIntervalSeconds, 5, 600));

        try
        {
            await Task.Delay(StartupDelay, stoppingToken);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var dispatcher = scope.ServiceProvider.GetRequiredService<IPushDispatchService>();
                var result = await dispatcher.ProcessDueAsync(stoppingToken);

                if (result.Notifications > 0 || result.ReceiptsChecked > 0)
                {
                    logger.LogInformation(
                        "Push dispatch cycle: {Notifications} notifications, {Submitted} submitted, {Failed} failed, {Receipts} receipts.",
                        result.Notifications,
                        result.Submitted,
                        result.Failed,
                        result.ReceiptsChecked);
                }

                // Appointment notices planned for the app (the Push rows of the reminder queue).
                var appointments = scope.ServiceProvider.GetRequiredService<IAppointmentPushService>();
                var appointmentResult = await appointments.ProcessDueAsync(stoppingToken);

                if (appointmentResult.Processed > 0)
                {
                    logger.LogInformation(
                        "Appointment push cycle: {Sent} sent, {Skipped} skipped, {Cancelled} cancelled, {Failed} failed, {Deferred} retrying.",
                        appointmentResult.Sent,
                        appointmentResult.Skipped,
                        appointmentResult.Cancelled,
                        appointmentResult.Failed,
                        appointmentResult.Deferred);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "The push dispatch cycle failed; it will run again next interval.");
            }

            try
            {
                await Task.Delay(interval, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }
}
