using Microsoft.Extensions.Logging.Abstractions;
using SukoonDesk.Api.Complaints;
using SukoonDesk.Api.Infrastructure;

namespace SukoonDesk.Api.Tests;

public sealed class RecordingEmailSender : IEmailSender
{
    public List<(string To, string Subject, string Html)> Sent { get; } = [];
    public bool IsConfigured => true;
    public string FromEmail => "noreply@test.local";
    public Task SendAsync(string to, string subject, string html, CancellationToken cancellationToken = default)
    {
        Sent.Add((to, subject, html));
        return Task.CompletedTask;
    }
}

public sealed class NoWhatsApp : IWhatsAppSender
{
    public bool IsConfigured => false;
    public Task SendAsync(string recipient, string message, CancellationToken cancellationToken = default) => Task.CompletedTask;
}

public static class Services
{
    public static (ComplaintModeration Moderation, ComplaintNotifier Notifier, RecordingEmailSender Email) For(AppDbContext db)
    {
        var email = new RecordingEmailSender();
        var dispatcher = new NotificationDispatcher(db, email, new NoWhatsApp(), NullLogger<NotificationDispatcher>.Instance);
        var notifier = new ComplaintNotifier(db, dispatcher);
        return (new ComplaintModeration(db, notifier), notifier, email);
    }
}
