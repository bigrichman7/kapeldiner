using System.Globalization;
using KapeldinerService.Domain.Events;
using KapeldinerService.Infrastructure.Postgres;
using KapeldinerService.Web.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace KapeldinerService.Web.Controllers;

[ApiController]
[Route("api/admin/email-delivery-log")]
[Authorize(Policy = "AdministratorOnly")]
public sealed class EmailDeliveryLogController(
    IDbContextFactory<KapeldinerServiceDbContext> contextFactory,
    TimeProvider timeProvider) : ControllerBase
{
    private static readonly TimeZoneInfo MoscowTimeZone =
        TimeZoneInfo.FindSystemTimeZoneById("Europe/Moscow");

    [HttpGet]
    public async Task<IActionResult> GetLog(
        [FromQuery] string? date,
        CancellationToken cancellationToken)
    {
        DateTime nowUtc = timeProvider.GetUtcNow().UtcDateTime;
        DateOnly selectedDate = DateOnly.FromDateTime(
            TimeZoneInfo.ConvertTime(
                new DateTimeOffset(DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc)),
                MoscowTimeZone).DateTime);

        if (!string.IsNullOrWhiteSpace(date)
            && (!DateOnly.TryParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out selectedDate)))
        {
            return BadRequest(ApiResponse.Failure<object>(
                "INVALID_DATE",
                "Укажите дату в формате yyyy-MM-dd."));
        }

        TimeSpan offset = MoscowTimeZone.GetUtcOffset(
            new DateTime(selectedDate.Year, selectedDate.Month, selectedDate.Day, 12, 0, 0, DateTimeKind.Unspecified));
        DateTime startUtc = new DateTimeOffset(
            selectedDate.Year,
            selectedDate.Month,
            selectedDate.Day,
            0,
            0,
            0,
            offset).UtcDateTime;
        DateTime endUtc = startUtc.AddDays(1);

        await using KapeldinerServiceDbContext dbContext =
            await contextFactory.CreateDbContextAsync(cancellationToken);
        EmailDeliveryLog[] entries = await dbContext.EmailDeliveryLogs
            .AsNoTracking()
            .Where(log => log.SentAtUtc >= startUtc && log.SentAtUtc < endUtc)
            .OrderByDescending(log => log.SentAtUtc)
            .ToArrayAsync(cancellationToken);

        EmailDeliveryLogResponse[] response = entries
            .Select(log => new EmailDeliveryLogResponse(
                log.Id,
                TimeZoneInfo.ConvertTime(
                    new DateTimeOffset(DateTime.SpecifyKind(log.SentAtUtc, DateTimeKind.Utc)),
                    MoscowTimeZone),
                log.Subject,
                log.RecipientName,
                log.RecipientEmail,
                log.Succeeded,
                log.ErrorMessage))
            .ToArray();
        return Ok(ApiResponse.Ok(response));
    }

    public sealed record EmailDeliveryLogResponse(
        Guid Id,
        DateTimeOffset SentAt,
        string Subject,
        string RecipientName,
        string RecipientEmail,
        bool Succeeded,
        string? ErrorMessage);
}
