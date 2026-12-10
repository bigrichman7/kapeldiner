using System.Net;
using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using KapeldinerService.Domain.Events;
using KapeldinerService.Domain.Reservations;
using KapeldinerService.Infrastructure.Postgres;
using KapeldinerService.Infrastructure.Postgres.Authentication;
using KapeldinerService.Web.Auth;
using Microsoft.EntityFrameworkCore;

namespace KapeldinerService.Tests.Api;

[CollectionDefinition("API integration tests", DisableParallelization = true)]
public sealed class ApiIntegrationTestGroup
{
}

[Collection("API integration tests")]
public sealed class EventManagementApiTests : IClassFixture<UserManagementApiFactory>
{
    private static readonly Guid ExistingUserId = Guid.Parse("00000000-0000-0000-0000-000000000001");
    private static readonly string[] FirstCancelSeat = ["1-1"];
    private static readonly string[] SecondCancelSeat = ["1-2"];
    private static readonly string[] InitialReservationSeats = ["1-1", "1-2"];
    private static readonly string[] ReplacementReservationSeats = ["1-2", "1-3"];
    private static readonly string[] OccupiedReservationSeat = ["1-1"];
    private static readonly string[] TicketReservationSeats = ["1-1", "1-2"];
    private static readonly string[] UpdatedTicketReservationSeats = ["1-3"];
    private readonly UserManagementApiFactory _factory;
    private readonly HttpClient _client;

    public EventManagementApiTests(UserManagementApiFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task UserCanDownloadAndEmailPdfTicketsForTheCurrentReservation()
    {
        await PrepareDatabaseAsync();
        _factory.EmailSender.TicketEmails.Clear();
        DateTimeOffset startAt = DateTimeOffset.UtcNow.AddHours(2);
        using HttpResponseMessage createResponse = await SendAsAdminAsync(
            HttpMethod.Post,
            "/api/admin/events",
            new
            {
                title = "Ticket performance",
                startAt,
                endAt = startAt.AddHours(2),
                quotas = new[] { new { userId = ExistingUserId, availableSeats = 4 } }
            });
        using JsonDocument createBody = await JsonDocument.ParseAsync(await createResponse.Content.ReadAsStreamAsync());
        Guid eventId = createBody.RootElement.GetProperty("data").GetProperty("eventId").GetGuid();
        using HttpResponseMessage publishResponse = await SendAsAdminAsync(
            HttpMethod.Post,
            $"/api/admin/events/{eventId:D}/publish");
        using HttpResponseMessage bookingResponse = await SendWithRoleAsync(
            HttpMethod.Put,
            $"/api/events/{eventId:D}/my-reservation",
            AuthRoles.User,
            new { seatIds = TicketReservationSeats });

        using HttpResponseMessage downloadResponse = await SendAsUserAsync(
            HttpMethod.Get,
            $"/api/events/{eventId:D}/my-reservation/tickets");
        byte[] firstPdf = await downloadResponse.Content.ReadAsByteArrayAsync();
        using HttpResponseMessage emailResponse = await SendWithRoleAsync(
            HttpMethod.Post,
            $"/api/events/{eventId:D}/my-reservation/tickets/email",
            AuthRoles.User,
            null);
        using JsonDocument emailBody = await JsonDocument.ParseAsync(await emailResponse.Content.ReadAsStreamAsync());

        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);
        Assert.Equal(HttpStatusCode.OK, publishResponse.StatusCode);
        Assert.Equal(HttpStatusCode.OK, bookingResponse.StatusCode);
        Assert.Equal(HttpStatusCode.OK, downloadResponse.StatusCode);
        Assert.Equal("application/pdf", downloadResponse.Content.Headers.ContentType?.MediaType);
        Assert.StartsWith("%PDF", System.Text.Encoding.ASCII.GetString(firstPdf), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.OK, emailResponse.StatusCode);
        Assert.Equal("event-user@example.com", emailBody.RootElement.GetProperty("data").GetProperty("email").GetString());
        TicketEmailRequest sentEmail = Assert.Single(_factory.EmailSender.TicketEmails);
        Assert.Equal("Ticket performance", sentEmail.EventTitle);
        Assert.StartsWith("%PDF", System.Text.Encoding.ASCII.GetString(sentEmail.Pdf.ToArray()), StringComparison.Ordinal);

        using HttpResponseMessage replaceResponse = await SendWithRoleAsync(
            HttpMethod.Put,
            $"/api/events/{eventId:D}/my-reservation",
            AuthRoles.User,
            new { seatIds = UpdatedTicketReservationSeats });
        using HttpResponseMessage updatedDownloadResponse = await SendAsUserAsync(
            HttpMethod.Get,
            $"/api/events/{eventId:D}/my-reservation/tickets");
        byte[] updatedPdf = await updatedDownloadResponse.Content.ReadAsByteArrayAsync();
        Assert.Equal(HttpStatusCode.OK, replaceResponse.StatusCode);
        Assert.Equal(HttpStatusCode.OK, updatedDownloadResponse.StatusCode);
        Assert.NotEqual(firstPdf.Length, updatedPdf.Length);

        await using KapeldinerServiceDbContext cleanupContext = await _factory.CreateDbContextAsync();
        EventItem eventToDelete = await cleanupContext.EventItems.SingleAsync(
            item => item.Id == new EventItemId(eventId));
        cleanupContext.EventItems.Remove(eventToDelete);
        await cleanupContext.SaveChangesAsync();
    }

    [Fact]
    public async Task AdministratorCanDownloadAndEmailPdfTicketsForASelectedQuotaReservation()
    {
        await PrepareDatabaseAsync();
        _factory.EmailSender.TicketEmails.Clear();
        DateTimeOffset startAt = DateTimeOffset.UtcNow.AddHours(2);
        using HttpResponseMessage createResponse = await SendAsAdminAsync(
            HttpMethod.Post,
            "/api/admin/events",
            new
            {
                title = "Admin ticket performance",
                startAt,
                endAt = startAt.AddHours(2),
                quotas = new[] { new { userId = ExistingUserId, availableSeats = 4 } }
            });
        using JsonDocument createBody = await JsonDocument.ParseAsync(await createResponse.Content.ReadAsStreamAsync());
        Guid eventId = createBody.RootElement.GetProperty("data").GetProperty("eventId").GetGuid();
        using HttpResponseMessage publishResponse = await SendAsAdminAsync(
            HttpMethod.Post,
            $"/api/admin/events/{eventId:D}/publish");
        using HttpResponseMessage bookingResponse = await SendAsAdminAsync(
            HttpMethod.Put,
            $"/api/admin/events/{eventId:D}/quotas/{ExistingUserId:D}/reservation",
            new { seatIds = TicketReservationSeats });

        string ticketPath = $"/api/admin/events/{eventId:D}/quotas/{ExistingUserId:D}/reservation/tickets";
        using HttpResponseMessage downloadResponse = await SendAsAdminAsync(HttpMethod.Get, ticketPath);
        byte[] pdf = await downloadResponse.Content.ReadAsByteArrayAsync();
        using HttpResponseMessage emailResponse = await SendAsAdminAsync(HttpMethod.Post, $"{ticketPath}/email");
        using JsonDocument emailBody = await JsonDocument.ParseAsync(await emailResponse.Content.ReadAsStreamAsync());
        using HttpResponseMessage forbiddenResponse = await SendWithRoleAsync(
            HttpMethod.Get,
            ticketPath,
            AuthRoles.User,
            null);

        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);
        Assert.Equal(HttpStatusCode.OK, publishResponse.StatusCode);
        Assert.Equal(HttpStatusCode.OK, bookingResponse.StatusCode);
        Assert.Equal(HttpStatusCode.OK, downloadResponse.StatusCode);
        Assert.Equal("application/pdf", downloadResponse.Content.Headers.ContentType?.MediaType);
        Assert.StartsWith("%PDF", System.Text.Encoding.ASCII.GetString(pdf), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.OK, emailResponse.StatusCode);
        Assert.Equal("event-user@example.com", emailBody.RootElement.GetProperty("data").GetProperty("email").GetString());
        TicketEmailRequest sentEmail = Assert.Single(_factory.EmailSender.TicketEmails);
        Assert.Equal("Event User", sentEmail.Name);
        Assert.Equal("Admin ticket performance", sentEmail.EventTitle);
        Assert.StartsWith("%PDF", System.Text.Encoding.ASCII.GetString(sentEmail.Pdf.ToArray()), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.Forbidden, forbiddenResponse.StatusCode);

        await using KapeldinerServiceDbContext cleanupContext = await _factory.CreateDbContextAsync();
        EventItem eventToDelete = await cleanupContext.EventItems.SingleAsync(
            item => item.Id == new EventItemId(eventId));
        cleanupContext.EventItems.Remove(eventToDelete);
        await cleanupContext.SaveChangesAsync();
    }

    [Fact]
    public async Task EventCreationRejectsInitialQuotaAboveHallCapacity()
    {
        await PrepareDatabaseAsync();
        DateTimeOffset startAt = DateTimeOffset.UtcNow.AddHours(2);
        using HttpResponseMessage response = await SendAsAdminAsync(
            HttpMethod.Post,
            "/api/admin/events",
            new
            {
                title = "Quota capacity validation",
                startAt,
                endAt = startAt.AddHours(1),
                quotas = new[] { new { userId = ExistingUserId, availableSeats = 644 } }
            });
        using JsonDocument body = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("VALIDATION_FAILED", body.RootElement.GetProperty("error").GetProperty("code").GetString());
        Assert.Contains(
            "643",
            Assert.Single(body.RootElement.GetProperty("error").GetProperty("fields")
                .GetProperty("quotas").EnumerateArray().Select(item => item.GetString()!)),
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task DraftVisibilityAndStatusTransitionsFollowEventAndQuotaAccess()
    {
        await PrepareDatabaseAsync();
        DateTimeOffset startAt = DateTimeOffset.UtcNow.AddHours(2);
        DateTimeOffset endAt = startAt.AddHours(3);
        using HttpResponseMessage createResponse = await SendAsAdminAsync(
            HttpMethod.Post,
            "/api/admin/events",
            new
            {
                title = "Opening performance",
                description = "First performance",
                startAt,
                endAt,
                quotas = new[] { new { userId = ExistingUserId, availableSeats = 5 } }
            });
        using JsonDocument createBody = await JsonDocument.ParseAsync(await createResponse.Content.ReadAsStreamAsync());
        Guid eventId = createBody.RootElement.GetProperty("data").GetProperty("eventId").GetGuid();

        using HttpResponseMessage hiddenDraftList = await SendAsUserAsync(HttpMethod.Get, "/api/events");
        using JsonDocument hiddenDraftListBody =
            await JsonDocument.ParseAsync(await hiddenDraftList.Content.ReadAsStreamAsync());
        using HttpResponseMessage hiddenDraft = await SendAsUserAsync(HttpMethod.Get, $"/api/events/{eventId:D}");
        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);
        Assert.Equal(TimeSpan.FromHours(3),
            createBody.RootElement.GetProperty("data").GetProperty("startAt").GetDateTimeOffset().Offset);
        Assert.Empty(hiddenDraftListBody.RootElement.GetProperty("data").EnumerateArray());
        Assert.Equal(HttpStatusCode.NotFound, hiddenDraft.StatusCode);

        using HttpResponseMessage publishResponse = await SendAsAdminAsync(
            HttpMethod.Post,
            $"/api/admin/events/{eventId:D}/publish");
        using JsonDocument publishBody = await JsonDocument.ParseAsync(await publishResponse.Content.ReadAsStreamAsync());
        using HttpResponseMessage visibleList = await SendAsUserAsync(HttpMethod.Get, "/api/events");
        using JsonDocument visibleListBody =
            await JsonDocument.ParseAsync(await visibleList.Content.ReadAsStreamAsync());
        JsonElement visibleEvent = Assert.Single(visibleListBody.RootElement.GetProperty("data").EnumerateArray());
        Assert.Equal(HttpStatusCode.OK, publishResponse.StatusCode);
        Assert.Equal("published", visibleEvent.GetProperty("status").GetString());
        Assert.True(visibleEvent.GetProperty("bookingOpen").GetBoolean());
        Assert.Equal(5, visibleEvent.GetProperty("myQuota").GetProperty("availableSeats").GetInt32());
        Assert.Equal(0, visibleEvent.GetProperty("myQuota").GetProperty("usedSeats").GetInt32());
        Assert.Equal(5, visibleEvent.GetProperty("myQuota").GetProperty("remainingSeats").GetInt32());
        JsonElement notificationSummary = publishBody.RootElement.GetProperty("data").GetProperty("notifications");
        Assert.Equal(1, notificationSummary.GetProperty("recipientCount").GetInt32());
        Assert.Equal(1, notificationSummary.GetProperty("sentCount").GetInt32());
        Assert.Equal(0, notificationSummary.GetProperty("failedCount").GetInt32());
        EventQuotaEmailRequest sentEmail = Assert.Single(_factory.EmailSender.EventQuotaEmails);
        Assert.Equal("event-user@example.com", sentEmail.Email);
        Assert.Equal("Event User", sentEmail.Name);
        Assert.Equal("Opening performance", sentEmail.EventTitle);
        Assert.Equal(startAt.ToOffset(TimeSpan.FromHours(3)), sentEmail.StartAt);
        Assert.Equal(5, sentEmail.AvailableSeats);

        using HttpResponseMessage repeatedPublish = await SendAsAdminAsync(
            HttpMethod.Post,
            $"/api/admin/events/{eventId:D}/publish");
        Assert.Equal(HttpStatusCode.Conflict, repeatedPublish.StatusCode);
        Assert.Single(_factory.EmailSender.EventQuotaEmails);

        using HttpResponseMessage adminDetail = await SendAsAdminAsync(
            HttpMethod.Get,
            $"/api/admin/events/{eventId:D}");
        using JsonDocument adminDetailBody =
            await JsonDocument.ParseAsync(await adminDetail.Content.ReadAsStreamAsync());
        Assert.Equal(5, Assert.Single(adminDetailBody.RootElement.GetProperty("data")
            .GetProperty("quotas").EnumerateArray()).GetProperty("availableSeats").GetInt32());
        Assert.Equal(5, Assert.Single(adminDetailBody.RootElement.GetProperty("data")
            .GetProperty("quotas").EnumerateArray()).GetProperty("remainingSeats").GetInt32());

        using HttpResponseMessage updateResponse = await SendAsAdminAsync(
            HttpMethod.Patch,
            $"/api/admin/events/{eventId:D}",
            new { title = "Updated performance", endAt = endAt.AddHours(1) });
        using JsonDocument updateBody = await JsonDocument.ParseAsync(await updateResponse.Content.ReadAsStreamAsync());
        Assert.Equal(HttpStatusCode.OK, updateResponse.StatusCode);
        Assert.Equal("Updated performance", updateBody.RootElement.GetProperty("data").GetProperty("title").GetString());
        Assert.Empty(_factory.EmailSender.EventRescheduledEmails);

        DateTimeOffset rescheduledStartAt = startAt.AddDays(1);
        DateTimeOffset rescheduledEndAt = endAt.AddDays(1).AddHours(1);
        using HttpResponseMessage rescheduleResponse = await SendAsAdminAsync(
            HttpMethod.Patch,
            $"/api/admin/events/{eventId:D}",
            new { startAt = rescheduledStartAt, endAt = rescheduledEndAt });
        Assert.Equal(HttpStatusCode.OK, rescheduleResponse.StatusCode);
        EventRescheduledEmailRequest rescheduledEmail =
            Assert.Single(_factory.EmailSender.EventRescheduledEmails);
        Assert.Equal("event-user@example.com", rescheduledEmail.Email);
        Assert.Equal("Event User", rescheduledEmail.Name);
        Assert.Equal("Updated performance", rescheduledEmail.EventTitle);
        Assert.Equal(startAt.ToOffset(TimeSpan.FromHours(3)), rescheduledEmail.PreviousStartAt);
        Assert.Equal(rescheduledStartAt.ToOffset(TimeSpan.FromHours(3)), rescheduledEmail.NewStartAt);
        Assert.Equal(5, rescheduledEmail.AvailableSeats);

        using HttpResponseMessage cancelResponse = await SendAsAdminAsync(
            HttpMethod.Post,
            $"/api/admin/events/{eventId:D}/cancel");
        using JsonDocument cancelBody = await JsonDocument.ParseAsync(await cancelResponse.Content.ReadAsStreamAsync());
        JsonElement cancellationNotifications = cancelBody.RootElement.GetProperty("data").GetProperty("notifications");
        using HttpResponseMessage hiddenCancelled = await SendAsUserAsync(HttpMethod.Get, $"/api/events/{eventId:D}");
        Assert.Equal(HttpStatusCode.OK, cancelResponse.StatusCode);
        Assert.Equal(1, cancellationNotifications.GetProperty("recipientCount").GetInt32());
        Assert.Equal(1, cancellationNotifications.GetProperty("sentCount").GetInt32());
        Assert.Equal(0, cancellationNotifications.GetProperty("failedCount").GetInt32());
        EventCancellationEmailRequest cancellationEmail = Assert.Single(_factory.EmailSender.EventCancellationEmails);
        Assert.Equal("event-user@example.com", cancellationEmail.Email);
        Assert.Equal("Updated performance", cancellationEmail.EventTitle);
        Assert.Equal("First performance", cancellationEmail.EventDescription);
        Assert.Equal(rescheduledStartAt.ToOffset(TimeSpan.FromHours(3)), cancellationEmail.StartAt);
        Assert.Equal(rescheduledEndAt.ToOffset(TimeSpan.FromHours(3)), cancellationEmail.EndAt);
        Assert.Equal(5, cancellationEmail.AvailableSeats);
        Assert.Equal(HttpStatusCode.NotFound, hiddenCancelled.StatusCode);
    }

    [Fact]
    public async Task AdministratorCanDeleteOnlyUnpublishedEventsAndTheirBookingData()
    {
        await PrepareDatabaseAsync();
        DateTimeOffset startAt = DateTimeOffset.UtcNow.AddHours(2);
        using HttpResponseMessage draftCreateResponse = await SendAsAdminAsync(
            HttpMethod.Post,
            "/api/admin/events",
            new
            {
                title = $"Draft performance {Guid.NewGuid():N}",
                startAt,
                endAt = startAt.AddHours(2)
            });
        using JsonDocument draftCreateBody =
            await JsonDocument.ParseAsync(await draftCreateResponse.Content.ReadAsStreamAsync());
        Guid draftEventId = draftCreateBody.RootElement.GetProperty("data").GetProperty("eventId").GetGuid();
        using HttpResponseMessage draftDeleteResponse = await SendAsAdminAsync(
            HttpMethod.Delete,
            $"/api/admin/events/{draftEventId:D}");
        Assert.Equal(HttpStatusCode.Created, draftCreateResponse.StatusCode);
        Assert.Equal(HttpStatusCode.OK, draftDeleteResponse.StatusCode);

        using HttpResponseMessage createResponse = await SendAsAdminAsync(
            HttpMethod.Post,
            "/api/admin/events",
            new
            {
                title = $"Deletable performance {Guid.NewGuid():N}",
                startAt,
                endAt = startAt.AddHours(2),
                quotas = new[] { new { userId = ExistingUserId, availableSeats = 2 } }
            });
        using JsonDocument createBody = await JsonDocument.ParseAsync(await createResponse.Content.ReadAsStreamAsync());
        Guid eventId = createBody.RootElement.GetProperty("data").GetProperty("eventId").GetGuid();
        using HttpResponseMessage publishResponse = await SendAsAdminAsync(
            HttpMethod.Post,
            $"/api/admin/events/{eventId:D}/publish");
        using HttpResponseMessage bookingResponse = await SendAsAdminAsync(
            HttpMethod.Put,
            $"/api/admin/events/{eventId:D}/quotas/{ExistingUserId:D}/reservation",
            new { seatIds = OccupiedReservationSeat });

        using HttpResponseMessage publishedDeleteResponse = await SendAsAdminAsync(
            HttpMethod.Delete,
            $"/api/admin/events/{eventId:D}");
        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);
        Assert.Equal(HttpStatusCode.OK, publishResponse.StatusCode);
        Assert.Equal(HttpStatusCode.OK, bookingResponse.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, publishedDeleteResponse.StatusCode);

        using HttpResponseMessage cancelResponse = await SendAsAdminAsync(
            HttpMethod.Post,
            $"/api/admin/events/{eventId:D}/cancel");
        using HttpResponseMessage deleteResponse = await SendAsAdminAsync(
            HttpMethod.Delete,
            $"/api/admin/events/{eventId:D}");
        Assert.Equal(HttpStatusCode.OK, cancelResponse.StatusCode);
        Assert.Equal(HttpStatusCode.OK, deleteResponse.StatusCode);

        await using KapeldinerServiceDbContext verificationContext = await _factory.CreateDbContextAsync();
        Assert.False(await verificationContext.EventItems.AnyAsync(item => item.Id == new EventItemId(eventId)));
        Assert.False(await verificationContext.EventQuotas.AnyAsync(item => item.EventItemId == new EventItemId(eventId)));
        Assert.False(await verificationContext.Set<Reservation>().AnyAsync(item => item.EventItemId == new EventItemId(eventId)));
        Assert.False(await verificationContext.Set<ReservationSeat>().AnyAsync(item => item.EventItemId == new EventItemId(eventId)));
    }

    [Fact]
    public async Task FailedCancellationNotificationsDoNotUndoCancellationAndAreReported()
    {
        await PrepareDatabaseAsync();
        _factory.EmailSender.EventCancellationResult = EmailSendResult.Failed;
        DateTimeOffset startAt = DateTimeOffset.UtcNow.AddHours(2);
        using HttpResponseMessage createResponse = await SendAsAdminAsync(
            HttpMethod.Post,
            "/api/admin/events",
            new
            {
                title = "Cancelled performance",
                description = "Cancelled event details",
                startAt,
                endAt = startAt.AddHours(1),
                quotas = new[] { new { userId = ExistingUserId, availableSeats = 2 } }
            });
        using JsonDocument createBody = await JsonDocument.ParseAsync(await createResponse.Content.ReadAsStreamAsync());
        Guid eventId = createBody.RootElement.GetProperty("data").GetProperty("eventId").GetGuid();

        using HttpResponseMessage cancelResponse = await SendAsAdminAsync(
            HttpMethod.Post,
            $"/api/admin/events/{eventId:D}/cancel");
        using JsonDocument cancelBody = await JsonDocument.ParseAsync(await cancelResponse.Content.ReadAsStreamAsync());
        JsonElement notificationSummary = cancelBody.RootElement.GetProperty("data").GetProperty("notifications");

        Assert.Equal(HttpStatusCode.OK, cancelResponse.StatusCode);
        Assert.Equal(1, notificationSummary.GetProperty("recipientCount").GetInt32());
        Assert.Equal(0, notificationSummary.GetProperty("sentCount").GetInt32());
        Assert.Equal(1, notificationSummary.GetProperty("failedCount").GetInt32());
        Assert.Equal("EMAIL_DELIVERY_FAILED", Assert.Single(notificationSummary.GetProperty("failures")
            .EnumerateArray()).GetProperty("code").GetString());
        Assert.Equal("Cancelled event details",
            Assert.Single(_factory.EmailSender.EventCancellationEmails).EventDescription);

        await using KapeldinerServiceDbContext dbContext = await _factory.CreateDbContextAsync();
        EventItem cancelledEvent = await dbContext.EventItems.SingleAsync(item => item.Id == new EventItemId(eventId));
        Assert.Equal(StatusEvent.Cancelled, cancelledEvent.Status);
    }

    [Fact]
    public async Task FailedOrInvalidQuotaNotificationsDoNotUndoPublicationAndAreReported()
    {
        await PrepareDatabaseAsync();
        Guid secondUserId = Guid.NewGuid();
        await using (KapeldinerServiceDbContext dbContext = await _factory.CreateDbContextAsync())
        {
            AuthUser firstUser = await dbContext.AuthUsers.SingleAsync(user => user.Id == ExistingUserId);
            firstUser.Email = " ";
            dbContext.AuthUsers.Add(new AuthUser
            {
                Id = secondUserId,
                Login = "notification-user",
                NormalizedLogin = "NOTIFICATION-USER",
                Name = "Notification User",
                Email = "notification-user@example.com",
                NormalizedEmail = "NOTIFICATION-USER@EXAMPLE.COM",
                PasswordHash = "not-used",
                Role = AuthRoles.User,
                CreatedAtUtc = DateTime.UtcNow
            });
            await dbContext.SaveChangesAsync();
        }
        _factory.EmailSender.EventQuotaResult = EmailSendResult.Failed;

        DateTimeOffset startAt = DateTimeOffset.UtcNow.AddHours(2);
        using HttpResponseMessage createResponse = await SendAsAdminAsync(
            HttpMethod.Post,
            "/api/admin/events",
            new
            {
                title = "Notification failure performance",
                startAt,
                endAt = startAt.AddHours(1),
                quotas = new[]
                {
                    new { userId = ExistingUserId, availableSeats = 3 },
                    new { userId = secondUserId, availableSeats = 4 }
                }
            });
        using JsonDocument createBody = await JsonDocument.ParseAsync(await createResponse.Content.ReadAsStreamAsync());
        Guid eventId = createBody.RootElement.GetProperty("data").GetProperty("eventId").GetGuid();

        using HttpResponseMessage publishResponse = await SendAsAdminAsync(
            HttpMethod.Post,
            $"/api/admin/events/{eventId:D}/publish");
        using JsonDocument publishBody = await JsonDocument.ParseAsync(await publishResponse.Content.ReadAsStreamAsync());
        JsonElement notificationSummary = publishBody.RootElement.GetProperty("data").GetProperty("notifications");
        string[] failureCodes = notificationSummary.GetProperty("failures").EnumerateArray()
            .Select(failure => failure.GetProperty("code").GetString()!)
            .ToArray();

        Assert.Equal(HttpStatusCode.OK, publishResponse.StatusCode);
        Assert.Equal(2, notificationSummary.GetProperty("recipientCount").GetInt32());
        Assert.Equal(0, notificationSummary.GetProperty("sentCount").GetInt32());
        Assert.Equal(2, notificationSummary.GetProperty("failedCount").GetInt32());
        Assert.Contains("EMAIL_INVALID", failureCodes);
        Assert.Contains("EMAIL_DELIVERY_FAILED", failureCodes);
        Assert.Equal("notification-user@example.com", Assert.Single(_factory.EmailSender.EventQuotaEmails).Email);

        await using (KapeldinerServiceDbContext dbContext = await _factory.CreateDbContextAsync())
        {
            EventItem publishedEvent = await dbContext.EventItems.SingleAsync(item => item.Id == new EventItemId(eventId));
            Assert.Equal(StatusEvent.Published, publishedEvent.Status);
        }

        using HttpResponseMessage repeatedPublish = await SendAsAdminAsync(
            HttpMethod.Post,
            $"/api/admin/events/{eventId:D}/publish");
        Assert.Equal(HttpStatusCode.Conflict, repeatedPublish.StatusCode);
        Assert.Single(_factory.EmailSender.EventQuotaEmails);
    }

    [Fact]
    public async Task UserCannotSeePublishedEventWithoutPositiveQuota()
    {
        await PrepareDatabaseAsync();
        DateTimeOffset startAt = DateTimeOffset.UtcNow.AddHours(2);
        using HttpResponseMessage createResponse = await SendAsAdminAsync(
            HttpMethod.Post,
            "/api/admin/events",
            new
            {
                title = "Unassigned performance",
                startAt,
                endAt = startAt.AddHours(1),
                quotas = Array.Empty<object>()
            });
        using JsonDocument createBody = await JsonDocument.ParseAsync(await createResponse.Content.ReadAsStreamAsync());
        Guid eventId = createBody.RootElement.GetProperty("data").GetProperty("eventId").GetGuid();

        using HttpResponseMessage publishResponse = await SendAsAdminAsync(
            HttpMethod.Post,
            $"/api/admin/events/{eventId:D}/publish");
        using JsonDocument publishBody = await JsonDocument.ParseAsync(await publishResponse.Content.ReadAsStreamAsync());
        using HttpResponseMessage detailResponse = await SendAsUserAsync(HttpMethod.Get, $"/api/events/{eventId:D}");
        using HttpResponseMessage listResponse = await SendAsUserAsync(HttpMethod.Get, "/api/events");
        using JsonDocument listBody = await JsonDocument.ParseAsync(await listResponse.Content.ReadAsStreamAsync());

        Assert.Equal(HttpStatusCode.OK, publishResponse.StatusCode);
        JsonElement notifications = publishBody.RootElement.GetProperty("data").GetProperty("notifications");
        Assert.Equal(0, notifications.GetProperty("recipientCount").GetInt32());
        Assert.Equal(0, notifications.GetProperty("sentCount").GetInt32());
        Assert.Empty(_factory.EmailSender.EventQuotaEmails);
        Assert.Equal(HttpStatusCode.NotFound, detailResponse.StatusCode);
        Assert.Empty(listBody.RootElement.GetProperty("data").EnumerateArray());
    }

    [Fact]
    public async Task InvalidEventDatesAreRejectedWithFieldValidation()
    {
        await PrepareDatabaseAsync();
        DateTimeOffset startAt = DateTimeOffset.UtcNow.AddHours(2);
        using HttpResponseMessage response = await SendAsAdminAsync(
            HttpMethod.Post,
            "/api/admin/events",
            new
            {
                title = "Invalid performance",
                startAt,
                endAt = startAt,
                quotas = Array.Empty<object>()
            });
        using JsonDocument body = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("VALIDATION_FAILED", body.RootElement.GetProperty("error").GetProperty("code").GetString());
        Assert.True(body.RootElement.GetProperty("error").GetProperty("fields").TryGetProperty("endAt", out _));
    }

    [Fact]
    public async Task ApiReadPersistsCompletionOfEndedEvents()
    {
        await PrepareDatabaseAsync();
        DateTime nowUtc = DateTime.UtcNow;
        DateTime oldStart = nowUtc.AddDays(-2);
        EventItem endedEvent = EventItem.Create(
            "Ended performance",
            null,
            oldStart,
            nowUtc.AddMinutes(-1),
            nowUtc.AddDays(-3)).Value;
        await using (KapeldinerServiceDbContext dbContext = await _factory.CreateDbContextAsync())
        {
            dbContext.EventItems.Add(endedEvent);
            await dbContext.SaveChangesAsync();
        }

        using HttpResponseMessage response = await SendAsAdminAsync(HttpMethod.Get, "/api/admin/events");
        await using KapeldinerServiceDbContext verificationContext = await _factory.CreateDbContextAsync();
        EventItem savedEvent = await verificationContext.EventItems
            .SingleAsync(item => item.Id == endedEvent.Id);
        using JsonDocument body = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(StatusEvent.Completed, savedEvent.Status);
        Assert.Equal("completed", body.RootElement.GetProperty("data").EnumerateArray()
            .Single(item => item.GetProperty("eventId").GetGuid() == endedEvent.Id.Value)
            .GetProperty("status").GetString());
    }

    [Fact]
    public async Task AdminEventHistorySupportsSearchSortAndPagination()
    {
        await PrepareDatabaseAsync();
        string searchTerm = $"History-{Guid.NewGuid():N}";
        DateTimeOffset firstStart = DateTimeOffset.UtcNow.AddDays(2);
        foreach ((string suffix, DateTimeOffset startAt) in new[]
                 {
                     ("First", firstStart),
                     ("Second", firstStart.AddDays(1)),
                     ("Third", firstStart.AddDays(2))
                 })
        {
            using HttpResponseMessage createResponse = await SendAsAdminAsync(
                HttpMethod.Post,
                "/api/admin/events",
                new
                {
                    title = $"{searchTerm} {suffix}",
                    description = "Searchable event history",
                    startAt,
                    endAt = startAt.AddHours(2),
                    quotas = Array.Empty<object>()
                });
            Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);
            using JsonDocument createBody = await JsonDocument.ParseAsync(
                await createResponse.Content.ReadAsStreamAsync());
            Assert.NotEqual(Guid.Empty,
                createBody.RootElement.GetProperty("data").GetProperty("eventId").GetGuid());
        }

        string query = $"/api/admin/events?period=upcoming&search={searchTerm}"
            + "&sortBy=startAt&sortOrder=desc&page=1&pageSize=2";
        using HttpResponseMessage firstPage = await SendAsAdminAsync(HttpMethod.Get, query);
        using JsonDocument firstPageBody = await JsonDocument.ParseAsync(
            await firstPage.Content.ReadAsStreamAsync());
        JsonElement[] firstPageEvents = firstPageBody.RootElement.GetProperty("data").EnumerateArray().ToArray();

        Assert.Equal(HttpStatusCode.OK, firstPage.StatusCode);
        Assert.Equal("3", firstPage.Headers.GetValues("X-Total-Count").Single());
        Assert.Equal("1", firstPage.Headers.GetValues("X-Page").Single());
        Assert.Equal("2", firstPage.Headers.GetValues("X-Page-Size").Single());
        Assert.Equal($"{searchTerm} Third", firstPageEvents[0].GetProperty("title").GetString());
        Assert.Equal($"{searchTerm} Second", firstPageEvents[1].GetProperty("title").GetString());

        using HttpResponseMessage secondPage = await SendAsAdminAsync(
            HttpMethod.Get,
            $"/api/admin/events?period=upcoming&search={searchTerm}&sortBy=startAt&sortOrder=desc&page=2&pageSize=2");
        using JsonDocument secondPageBody = await JsonDocument.ParseAsync(
            await secondPage.Content.ReadAsStreamAsync());
        Assert.Equal($"{searchTerm} First", Assert.Single(
            secondPageBody.RootElement.GetProperty("data").EnumerateArray()).GetProperty("title").GetString());
    }

    [Fact]
    public async Task CompletedEventReservationsRemainReadableAndCannotBeChangedOrDeleted()
    {
        await PrepareDatabaseAsync();
        DateTimeOffset startAt = DateTimeOffset.UtcNow.AddHours(2);
        using HttpResponseMessage createResponse = await SendAsAdminAsync(
            HttpMethod.Post,
            "/api/admin/events",
            new
            {
                title = $"Read-only history {Guid.NewGuid():N}",
                startAt,
                endAt = startAt.AddHours(2),
                quotas = new[] { new { userId = ExistingUserId, availableSeats = 2 } }
            });
        using JsonDocument createBody = await JsonDocument.ParseAsync(await createResponse.Content.ReadAsStreamAsync());
        Guid eventId = createBody.RootElement.GetProperty("data").GetProperty("eventId").GetGuid();
        using HttpResponseMessage publishResponse = await SendAsAdminAsync(
            HttpMethod.Post,
            $"/api/admin/events/{eventId:D}/publish");
        using HttpResponseMessage bookingResponse = await SendAsAdminAsync(
            HttpMethod.Put,
            $"/api/admin/events/{eventId:D}/quotas/{ExistingUserId:D}/reservation",
            new { seatIds = OccupiedReservationSeat });
        Assert.Equal(HttpStatusCode.OK, publishResponse.StatusCode);
        Assert.Equal(HttpStatusCode.OK, bookingResponse.StatusCode);

        DateTime endedAt = DateTime.UtcNow.AddMinutes(-1);
        await using (KapeldinerServiceDbContext dbContext = await _factory.CreateDbContextAsync())
        {
            await dbContext.EventItems
                .Where(item => item.Id == new EventItemId(eventId))
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(item => item.StardAt, endedAt.AddHours(-2))
                    .SetProperty(item => item.EndAt, endedAt));
        }

        using HttpResponseMessage historyResponse = await SendAsAdminAsync(
            HttpMethod.Get,
            $"/api/admin/events?period=past&search=Read-only%20history&status=completed");
        using JsonDocument historyBody = await JsonDocument.ParseAsync(await historyResponse.Content.ReadAsStreamAsync());
        JsonElement historyEvent = Assert.Single(historyBody.RootElement.GetProperty("data").EnumerateArray());
        Assert.Equal(eventId, historyEvent.GetProperty("eventId").GetGuid());

        using HttpResponseMessage reservationsResponse = await SendAsAdminAsync(
            HttpMethod.Get,
            $"/api/admin/events/{eventId:D}/reservations");
        using JsonDocument reservationsBody =
            await JsonDocument.ParseAsync(await reservationsResponse.Content.ReadAsStreamAsync());
        Assert.Equal(OccupiedReservationSeat,
            Assert.Single(reservationsBody.RootElement.GetProperty("data").EnumerateArray())
                .GetProperty("seatIds").EnumerateArray().Select(seat => seat.GetString()!).ToArray());

        using HttpResponseMessage statisticsResponse = await SendAsAdminAsync(
            HttpMethod.Get,
            $"/api/admin/events/{eventId:D}/statistics");
        using JsonDocument statisticsBody =
            await JsonDocument.ParseAsync(await statisticsResponse.Content.ReadAsStreamAsync());
        JsonElement statistics = statisticsBody.RootElement.GetProperty("data");
        Assert.Equal(2, statistics.GetProperty("allocatedQuotaSeats").GetInt32());
        Assert.Equal(1, statistics.GetProperty("usedQuotaSeats").GetInt32());
        Assert.Equal(1, statistics.GetProperty("remainingQuotaSeats").GetInt32());
        Assert.Equal(1, statistics.GetProperty("reservationCount").GetInt32());

        using HttpResponseMessage userReplaceResponse = await SendWithRoleAsync(
            HttpMethod.Put,
            $"/api/events/{eventId:D}/my-reservation",
            AuthRoles.User,
            new { seatIds = ReplacementReservationSeats });
        using HttpResponseMessage userDeleteResponse = await SendAsUserAsync(
            HttpMethod.Delete,
            $"/api/events/{eventId:D}/my-reservation");
        using HttpResponseMessage adminReplaceResponse = await SendAsAdminAsync(
            HttpMethod.Put,
            $"/api/admin/events/{eventId:D}/quotas/{ExistingUserId:D}/reservation",
            new { seatIds = ReplacementReservationSeats });
        using HttpResponseMessage adminDeleteResponse = await SendAsAdminAsync(
            HttpMethod.Delete,
            $"/api/admin/events/{eventId:D}/quotas/{ExistingUserId:D}/reservation");
        Assert.Equal(HttpStatusCode.Conflict, userReplaceResponse.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, userDeleteResponse.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, adminReplaceResponse.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, adminDeleteResponse.StatusCode);

        await using KapeldinerServiceDbContext verificationContext = await _factory.CreateDbContextAsync();
        EventQuota quota = await verificationContext.EventQuotas
            .Include(item => item.Reservation)
            .ThenInclude(reservation => reservation!.ReservationSeats)
            .SingleAsync(item => item.EventItemId == new EventItemId(eventId)
                && item.UserId == ExistingUserId);
        Assert.Equal(1, quota.UsedSeats);
        Assert.Equal(OccupiedReservationSeat,
            quota.Reservation!.ReservationSeats.Select(seat => seat.SeatId).ToArray());
    }

    [Fact]
    public async Task RunningPublishedEventAllowsAdministratorChangesButNotUserBookings()
    {
        await PrepareDatabaseAsync();
        DateTime nowUtc = DateTime.UtcNow;
        DateTime startAt = nowUtc.AddMinutes(-30);
        DateTime endAt = nowUtc.AddHours(1);
        EventItem runningEvent = EventItem.Create(
            "Running performance",
            null,
            startAt,
            endAt,
            nowUtc.AddHours(-1)).Value;
        Assert.True(runningEvent.Publish(nowUtc.AddHours(-1)).IsSuccess);
        EventQuota quota = EventQuota.Create(runningEvent.Id, ExistingUserId, 5).Value;
        await using (KapeldinerServiceDbContext dbContext = await _factory.CreateDbContextAsync())
        {
            dbContext.EventItems.Add(runningEvent);
            dbContext.EventQuotas.Add(quota);
            await dbContext.SaveChangesAsync();
        }

        using HttpResponseMessage response = await SendAsUserAsync(HttpMethod.Get, $"/api/events/{runningEvent.Id.Value:D}");
        using JsonDocument body = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
        using HttpResponseMessage userBooking = await SendWithRoleAsync(
            HttpMethod.Put,
            $"/api/events/{runningEvent.Id.Value:D}/my-reservation",
            AuthRoles.User,
            new { seatIds = OccupiedReservationSeat });
        using HttpResponseMessage userCancellation = await SendAsUserAsync(
            HttpMethod.Delete,
            $"/api/events/{runningEvent.Id.Value:D}/my-reservation");
        using HttpResponseMessage administratorBooking = await SendAsAdminAsync(
            HttpMethod.Put,
            $"/api/admin/events/{runningEvent.Id.Value:D}/quotas/{ExistingUserId:D}/reservation",
            new { seatIds = OccupiedReservationSeat });
        using HttpResponseMessage quotaUpdate = await SendAsAdminAsync(
            HttpMethod.Put,
            $"/api/admin/events/{runningEvent.Id.Value:D}/quotas/{ExistingUserId:D}",
            new { availableSeats = 4 });
        using HttpResponseMessage rowDesignationUpdate = await SendAsAdminAsync(
            HttpMethod.Put,
            $"/api/admin/events/{runningEvent.Id.Value:D}/rows/1/designation",
            new { designation = "organization" });
        using JsonDocument rowDesignationBody =
            await JsonDocument.ParseAsync(await rowDesignationUpdate.Content.ReadAsStreamAsync());
        using HttpResponseMessage administratorCancellation = await SendAsAdminAsync(
            HttpMethod.Delete,
            $"/api/admin/events/{runningEvent.Id.Value:D}/quotas/{ExistingUserId:D}/reservation");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.False(body.RootElement.GetProperty("data").GetProperty("bookingOpen").GetBoolean());
        Assert.Equal(HttpStatusCode.Conflict, userBooking.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, userCancellation.StatusCode);
        Assert.Equal(HttpStatusCode.OK, administratorBooking.StatusCode);
        Assert.Equal(HttpStatusCode.OK, administratorCancellation.StatusCode);
        Assert.Equal(HttpStatusCode.OK, quotaUpdate.StatusCode);
        Assert.Equal(HttpStatusCode.OK, rowDesignationUpdate.StatusCode);
        Assert.True(rowDesignationBody.RootElement.GetProperty("data").GetProperty("assignedCount").GetInt32() > 0);
        Assert.Equal(1, rowDesignationBody.RootElement.GetProperty("data").GetProperty("skippedCount").GetInt32());
        await using KapeldinerServiceDbContext verificationContext = await _factory.CreateDbContextAsync();
        EventQuota savedQuota = await verificationContext.EventQuotas
            .SingleAsync(item => item.EventItemId == runningEvent.Id && item.UserId == ExistingUserId);
        Assert.Equal(4, savedQuota.AvailableSeats);
        Assert.Equal(0, savedQuota.UsedSeats);
        EventSeatDesignation[] savedDesignations = await verificationContext.EventSeatDesignations
            .Where(item => item.EventItemId == runningEvent.Id)
            .ToArrayAsync();
        Assert.Contains(savedDesignations,
            item => string.Equals(item.RowLabel, "1", StringComparison.Ordinal) && item.SeatNumber == 2);
        Assert.DoesNotContain(savedDesignations,
            item => string.Equals(item.RowLabel, "1", StringComparison.Ordinal) && item.SeatNumber == 1);
    }

    [Fact]
    public async Task AdministratorCanManageQuotasAndUsersOnlyReceiveTheirOwnQuota()
    {
        await PrepareDatabaseAsync();
        Guid secondUserId = Guid.NewGuid();
        await using (KapeldinerServiceDbContext dbContext = await _factory.CreateDbContextAsync())
        {
            dbContext.AuthUsers.Add(new AuthUser
            {
                Id = secondUserId,
                Login = "second-event-user",
                NormalizedLogin = "SECOND-EVENT-USER",
                Name = "Second Event User",
                Email = "second-event-user@example.com",
                NormalizedEmail = "SECOND-EVENT-USER@EXAMPLE.COM",
                PasswordHash = "not-used",
                Role = AuthRoles.User,
                CreatedAtUtc = DateTime.UtcNow
            });
            await dbContext.SaveChangesAsync();
        }

        DateTimeOffset startAt = DateTimeOffset.UtcNow.AddHours(2);
        using HttpResponseMessage createResponse = await SendAsAdminAsync(
            HttpMethod.Post,
            "/api/admin/events",
            new
            {
                title = "Quota management performance",
                startAt,
                endAt = startAt.AddHours(2),
                quotas = Array.Empty<object>()
            });
        using JsonDocument createBody = await JsonDocument.ParseAsync(await createResponse.Content.ReadAsStreamAsync());
        Guid eventId = createBody.RootElement.GetProperty("data").GetProperty("eventId").GetGuid();
        using HttpResponseMessage publishResponse = await SendAsAdminAsync(
            HttpMethod.Post,
            $"/api/admin/events/{eventId:D}/publish");

        using HttpResponseMessage firstQuotaResponse = await SendAsAdminAsync(
            HttpMethod.Put,
            $"/api/admin/events/{eventId:D}/quotas/{ExistingUserId:D}",
            new { availableSeats = 4 });
        using HttpResponseMessage secondQuotaResponse = await SendAsAdminAsync(
            HttpMethod.Put,
            $"/api/admin/events/{eventId:D}/quotas/{secondUserId:D}",
            new { availableSeats = 8 });
        Assert.Equal(2, _factory.EmailSender.EventQuotaEmails.Count);
        EventQuotaEmailRequest newlyAddedQuotaEmail =
            Assert.Single(_factory.EmailSender.EventQuotaEmails,
                email => string.Equals(email.Email, "event-user@example.com", StringComparison.Ordinal));
        Assert.Equal("event-user@example.com", newlyAddedQuotaEmail.Email);
        Assert.Equal(4, newlyAddedQuotaEmail.AvailableSeats);
        using HttpResponseMessage adminQuotasResponse = await SendAsAdminAsync(
            HttpMethod.Get,
            $"/api/admin/events/{eventId:D}/quotas");
        using JsonDocument adminQuotasBody =
            await JsonDocument.ParseAsync(await adminQuotasResponse.Content.ReadAsStreamAsync());
        using HttpResponseMessage adminQuotaResponse = await SendAsAdminAsync(
            HttpMethod.Get,
            $"/api/admin/events/{eventId:D}/quotas/{ExistingUserId:D}");
        using JsonDocument adminQuotaBody =
            await JsonDocument.ParseAsync(await adminQuotaResponse.Content.ReadAsStreamAsync());
        using HttpResponseMessage userEventsResponse = await SendAsUserAsync(HttpMethod.Get, "/api/events");
        using JsonDocument userEventsBody =
            await JsonDocument.ParseAsync(await userEventsResponse.Content.ReadAsStreamAsync());
        JsonElement userEvent = Assert.Single(userEventsBody.RootElement.GetProperty("data").EnumerateArray());

        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);
        Assert.Equal(HttpStatusCode.OK, publishResponse.StatusCode);
        Assert.Equal(HttpStatusCode.OK, firstQuotaResponse.StatusCode);
        Assert.Equal(HttpStatusCode.OK, secondQuotaResponse.StatusCode);
        Assert.Equal(HttpStatusCode.OK, adminQuotaResponse.StatusCode);
        Assert.Equal(2, adminQuotasBody.RootElement.GetProperty("data").GetArrayLength());
        JsonElement adminQuota = adminQuotaBody.RootElement.GetProperty("data");
        Assert.Equal(4, adminQuota.GetProperty("availableSeats").GetInt32());
        Assert.Equal(0, adminQuota.GetProperty("usedSeats").GetInt32());
        Assert.Equal(4, adminQuota.GetProperty("remainingSeats").GetInt32());
        Assert.Equal("event-user", adminQuota.GetProperty("login").GetString());
        Assert.Equal(4, userEvent.GetProperty("myQuota").GetProperty("availableSeats").GetInt32());
        Assert.Equal(4, userEvent.GetProperty("myQuota").GetProperty("remainingSeats").GetInt32());
        Assert.Equal(JsonValueKind.Null, userEvent.GetProperty("quotas").ValueKind);
        Assert.Equal(JsonValueKind.Null, userEvent.GetProperty("myQuota").GetProperty("userId").ValueKind);

        using HttpResponseMessage updateResponse = await SendAsAdminAsync(
            HttpMethod.Put,
            $"/api/admin/events/{eventId:D}/quotas/{ExistingUserId:D}",
            new { availableSeats = 5 });
        using HttpResponseMessage userDetailResponse = await SendAsUserAsync(
            HttpMethod.Get,
            $"/api/events/{eventId:D}");
        using JsonDocument userDetailBody =
            await JsonDocument.ParseAsync(await userDetailResponse.Content.ReadAsStreamAsync());
        Assert.Equal(HttpStatusCode.OK, updateResponse.StatusCode);
        Assert.Equal(5, userDetailBody.RootElement.GetProperty("data")
            .GetProperty("myQuota").GetProperty("remainingSeats").GetInt32());
        EventQuotaChangedEmailRequest changedQuotaEmail =
            Assert.Single(_factory.EmailSender.EventQuotaChangedEmails);
        Assert.Equal("event-user@example.com", changedQuotaEmail.Email);
        Assert.Equal(5, changedQuotaEmail.AvailableSeats);

        using HttpResponseMessage invalidQuotaResponse = await SendAsAdminAsync(
            HttpMethod.Put,
            $"/api/admin/events/{eventId:D}/quotas/{ExistingUserId:D}",
            new { availableSeats = -1 });
        Assert.Equal(HttpStatusCode.BadRequest, invalidQuotaResponse.StatusCode);

        using HttpResponseMessage deleteResponse = await SendAsAdminAsync(
            HttpMethod.Delete,
            $"/api/admin/events/{eventId:D}/quotas/{ExistingUserId:D}");
        using HttpResponseMessage removedUserEvent = await SendAsUserAsync(HttpMethod.Get, $"/api/events/{eventId:D}");
        Assert.Equal(HttpStatusCode.OK, deleteResponse.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, removedUserEvent.StatusCode);
        Assert.Single(_factory.EmailSender.EventAccessRemovedEmails);

        await using KapeldinerServiceDbContext cleanupContext = await _factory.CreateDbContextAsync();
        EventItem eventToDelete = await cleanupContext.EventItems.SingleAsync(item => item.Id == new EventItemId(eventId));
        cleanupContext.EventItems.Remove(eventToDelete);
        await cleanupContext.SaveChangesAsync();
    }

    [Fact]
    public async Task LoweringQuotaRequiresExactSeatCancellationsAndCannotDeleteActiveBookings()
    {
        await PrepareDatabaseAsync();
        DateTime nowUtc = DateTime.UtcNow;
        EventItem eventItem = EventItem.Create(
            "Quota reduction performance",
            null,
            nowUtc.AddHours(2),
            nowUtc.AddHours(4),
            nowUtc).Value;
        Assert.True(eventItem.Publish(nowUtc).IsSuccess);
        EventQuota quota = EventQuota.Create(eventItem.Id, ExistingUserId, 3).Value;
        Assert.True(quota.ReserveSeats(2).IsSuccess);
        Seat[] seats =
        [
            Seat.Create(1, 1, SeatType.booked).Value,
            Seat.Create(1, 2, SeatType.booked).Value
        ];
        var reservation = new Reservation(
            new ReservationId(Guid.NewGuid()),
            eventItem.Id,
            ExistingUserId,
            seats,
            quota.Id)
        {
            EventQuota = quota
        };
        quota.Reservation = reservation;
        eventItem.EventQuotas.Add(quota);
        await using (KapeldinerServiceDbContext dbContext = await _factory.CreateDbContextAsync())
        {
            dbContext.EventItems.Add(eventItem);
            dbContext.EventQuotas.Add(quota);
            dbContext.Add(reservation);
            await dbContext.SaveChangesAsync();
        }

        using HttpResponseMessage deleteWithBookings = await SendAsAdminAsync(
            HttpMethod.Delete,
            $"/api/admin/events/{eventItem.Id.Value:D}/quotas/{ExistingUserId:D}");
        using HttpResponseMessage missingCancellation = await SendAsAdminAsync(
            HttpMethod.Put,
            $"/api/admin/events/{eventItem.Id.Value:D}/quotas/{ExistingUserId:D}",
            new { availableSeats = 1 });
        using HttpResponseMessage firstCancellation = await SendAsAdminAsync(
            HttpMethod.Put,
            $"/api/admin/events/{eventItem.Id.Value:D}/quotas/{ExistingUserId:D}",
            new { availableSeats = 1, cancelSeatIds = FirstCancelSeat });

        Assert.Equal(HttpStatusCode.Conflict, deleteWithBookings.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, missingCancellation.StatusCode);
        Assert.Equal(HttpStatusCode.OK, firstCancellation.StatusCode);
        await using (KapeldinerServiceDbContext dbContext = await _factory.CreateDbContextAsync())
        {
            EventQuota updatedQuota = await dbContext.EventQuotas
                .Include(item => item.Reservation)
                .ThenInclude(item => item!.ReservationSeats)
                .SingleAsync(item => item.EventItemId == eventItem.Id && item.UserId == ExistingUserId);
            Assert.Equal(1, updatedQuota.AvailableSeats);
            Assert.Equal(1, updatedQuota.UsedSeats);
            Seat remainingSeat = Assert.Single(updatedQuota.Reservation!.ReservationSeats).Seat;
            Assert.Equal((1, 2), (remainingSeat.RowNumber, remainingSeat.SeatNumber));
        }

        using HttpResponseMessage finalCancellation = await SendAsAdminAsync(
            HttpMethod.Put,
            $"/api/admin/events/{eventItem.Id.Value:D}/quotas/{ExistingUserId:D}",
            new { availableSeats = 0, cancelSeatIds = SecondCancelSeat });
        Assert.Equal(HttpStatusCode.OK, finalCancellation.StatusCode);
        await using (KapeldinerServiceDbContext dbContext = await _factory.CreateDbContextAsync())
        {
            EventQuota updatedQuota = await dbContext.EventQuotas
                .SingleAsync(item => item.EventItemId == eventItem.Id && item.UserId == ExistingUserId);
            Assert.Equal(0, updatedQuota.AvailableSeats);
            Assert.Equal(0, updatedQuota.UsedSeats);
            Assert.False(await dbContext.Set<Reservation>().AnyAsync(item => item.EventQuotaId == updatedQuota.Id));
        }

        await using KapeldinerServiceDbContext cleanupContext = await _factory.CreateDbContextAsync();
        EventItem eventToDelete = await cleanupContext.EventItems.SingleAsync(item => item.Id == eventItem.Id);
        cleanupContext.EventItems.Remove(eventToDelete);
        await cleanupContext.SaveChangesAsync();
    }

    [Fact]
    public async Task ReservationCanBeReplacedAndCancelledAndOccupiedSeatsAreRejected()
    {
        await PrepareDatabaseAsync();
        Guid secondUserId = Guid.NewGuid();
        await using (KapeldinerServiceDbContext dbContext = await _factory.CreateDbContextAsync())
        {
            dbContext.AuthUsers.Add(new AuthUser
            {
                Id = secondUserId,
                Login = "reservation-user",
                NormalizedLogin = "RESERVATION-USER",
                Name = "Reservation User",
                Email = "reservation-user@example.com",
                NormalizedEmail = "RESERVATION-USER@EXAMPLE.COM",
                PasswordHash = "not-used",
                Role = AuthRoles.User,
                CreatedAtUtc = DateTime.UtcNow
            });
            await dbContext.SaveChangesAsync();
        }

        DateTimeOffset startAt = DateTimeOffset.UtcNow.AddHours(2);
        using HttpResponseMessage createResponse = await SendAsAdminAsync(
            HttpMethod.Post,
            "/api/admin/events",
            new
            {
                title = "Reservation test performance",
                startAt,
                endAt = startAt.AddHours(2),
                quotas = new[] { new { userId = ExistingUserId, availableSeats = 3 } }
            });
        using JsonDocument createBody = await JsonDocument.ParseAsync(await createResponse.Content.ReadAsStreamAsync());
        Guid eventId = createBody.RootElement.GetProperty("data").GetProperty("eventId").GetGuid();
        using HttpResponseMessage publishResponse = await SendAsAdminAsync(
            HttpMethod.Post,
            $"/api/admin/events/{eventId:D}/publish");
        using HttpResponseMessage secondQuota = await SendAsAdminAsync(
            HttpMethod.Put,
            $"/api/admin/events/{eventId:D}/quotas/{secondUserId:D}",
            new { availableSeats = 3 });

        using HttpResponseMessage firstBooking = await SendWithRoleAsync(
            HttpMethod.Put,
            $"/api/events/{eventId:D}/my-reservation",
            AuthRoles.User,
            new { seatIds = InitialReservationSeats });
        using HttpResponseMessage collidingBooking = await SendAsAdminAsync(
            HttpMethod.Put,
            $"/api/admin/events/{eventId:D}/quotas/{secondUserId:D}/reservation",
            new { seatIds = OccupiedReservationSeat });
        using HttpResponseMessage replaceBooking = await SendWithRoleAsync(
            HttpMethod.Put,
            $"/api/events/{eventId:D}/my-reservation",
            AuthRoles.User,
            new { seatIds = ReplacementReservationSeats });
        using HttpResponseMessage cancelBooking = await SendAsUserAsync(
            HttpMethod.Delete,
            $"/api/events/{eventId:D}/my-reservation");

        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);
        Assert.Equal(HttpStatusCode.OK, publishResponse.StatusCode);
        Assert.Equal(HttpStatusCode.OK, secondQuota.StatusCode);
        string firstBookingBody = await firstBooking.Content.ReadAsStringAsync();
        Assert.True(firstBooking.StatusCode == HttpStatusCode.OK, firstBookingBody);
        Assert.Equal(HttpStatusCode.Conflict, collidingBooking.StatusCode);
        using JsonDocument collisionBody = await JsonDocument.ParseAsync(await collidingBooking.Content.ReadAsStreamAsync());
        Assert.Equal("SEAT_ALREADY_BOOKED", collisionBody.RootElement.GetProperty("error").GetProperty("code").GetString());
        string replaceBodyText = await replaceBooking.Content.ReadAsStringAsync();
        Assert.True(replaceBooking.StatusCode == HttpStatusCode.OK, replaceBodyText);
        string cancelBodyText = await cancelBooking.Content.ReadAsStringAsync();
        Assert.True(cancelBooking.StatusCode == HttpStatusCode.OK, cancelBodyText);

        await using (KapeldinerServiceDbContext dbContext = await _factory.CreateDbContextAsync())
        {
            EventQuota quota = await dbContext.EventQuotas
                .Include(item => item.Reservation)
                .ThenInclude(reservation => reservation!.ReservationSeats)
                .SingleAsync(item => item.EventItemId == new EventItemId(eventId) && item.UserId == ExistingUserId);
            Assert.Equal(0, quota.UsedSeats);
            Assert.Null(quota.Reservation);
            Assert.False(await dbContext.Set<ReservationSeat>()
                .AnyAsync(seat => seat.EventItemId == new EventItemId(eventId)));
        }

        await using KapeldinerServiceDbContext cleanupContext = await _factory.CreateDbContextAsync();
        EventItem eventToDelete = await cleanupContext.EventItems.SingleAsync(item => item.Id == new EventItemId(eventId));
        cleanupContext.EventItems.Remove(eventToDelete);
        await cleanupContext.SaveChangesAsync();
    }

    [Fact]
    public async Task AdminStatisticsAggregateAllEventsAndExposeOnlyVerifiedTicketsToAdministrators()
    {
        await PrepareDatabaseAsync();
        Guid departmentId = Guid.NewGuid();
        DateTime nowUtc = DateTime.UtcNow;
        EventItem firstEvent = EventItem.Create(
            "Statistics event one",
            null,
            nowUtc.AddHours(3),
            nowUtc.AddHours(5),
            nowUtc).Value;
        EventItem secondEvent = EventItem.Create(
            "Statistics event two",
            null,
            nowUtc.AddHours(6),
            nowUtc.AddHours(8),
            nowUtc).Value;
        firstEvent.Publish(nowUtc);
        secondEvent.Publish(nowUtc);

        EventQuota firstQuota = EventQuota.Create(firstEvent.Id, departmentId, 4).Value;
        EventQuota secondQuota = EventQuota.Create(secondEvent.Id, departmentId, 5).Value;
        Reservation firstReservation = Reservation.Create(
            firstEvent.Id,
            departmentId,
            [Seat.Create("1", 1, SeatType.booked).Value, Seat.Create("1", 2, SeatType.booked).Value],
            firstQuota).Value;
        Reservation secondReservation = Reservation.Create(
            secondEvent.Id,
            departmentId,
            [Seat.Create("2", 1, SeatType.booked).Value],
            secondQuota).Value;
        firstQuota.ReserveSeats(2);
        secondQuota.ReserveSeats(1);
        firstReservation.ReservationSeats[0].MarkVerified(nowUtc);
        secondReservation.ReservationSeats[0].MarkVerified(nowUtc);

        int previousAllocatedSeats;
        await using (KapeldinerServiceDbContext dbContext = await _factory.CreateDbContextAsync())
        {
            dbContext.Entry(firstEvent).Property(item => item.StardAt).CurrentValue = nowUtc.AddHours(-3);
            dbContext.Entry(firstEvent).Property(item => item.EndAt).CurrentValue = nowUtc.AddHours(-1);
            previousAllocatedSeats = await (
                from quota in dbContext.EventQuotas
                join item in dbContext.EventItems on quota.EventItemId equals item.Id
                where item.EndAt <= nowUtc
                    && (item.Status == StatusEvent.Published || item.Status == StatusEvent.Completed)
                select (int?)quota.AvailableSeats)
                .SumAsync() ?? 0;
            dbContext.AuthUsers.Add(new AuthUser
            {
                Id = departmentId,
                Login = $"statistics-{departmentId:N}",
                NormalizedLogin = $"STATISTICS-{departmentId:N}".ToUpperInvariant(),
                Name = "Statistics department",
                Email = $"statistics-{departmentId:N}@example.com",
                NormalizedEmail = $"STATISTICS-{departmentId:N}@EXAMPLE.COM".ToUpperInvariant(),
                PasswordHash = "not-used",
                Role = AuthRoles.User,
                CreatedAtUtc = nowUtc
            });
            dbContext.EventItems.AddRange(firstEvent, secondEvent);
            dbContext.EventQuotas.AddRange(firstQuota, secondQuota);
            dbContext.Set<Reservation>().AddRange(firstReservation, secondReservation);
            await dbContext.SaveChangesAsync();
        }

        using HttpResponseMessage allResponse = await SendAsAdminAsync(HttpMethod.Get, "/api/admin/statistics");
        using JsonDocument allBody = await JsonDocument.ParseAsync(await allResponse.Content.ReadAsStreamAsync());
        JsonElement allStatistics = allBody.RootElement.GetProperty("data");
        JsonElement department = Assert.Single(allStatistics.GetProperty("departments").EnumerateArray());
        Assert.Equal(HttpStatusCode.OK, allResponse.StatusCode);
        Assert.Equal(previousAllocatedSeats + 4, allStatistics.GetProperty("totalAllocatedQuotaSeats").GetInt32());
        Assert.Equal(4, allStatistics.GetProperty("allocatedQuotaSeats").GetInt32());
        Assert.Equal(2, allStatistics.GetProperty("bookedSeats").GetInt32());
        Assert.Equal(1, allStatistics.GetProperty("verifiedSeats").GetInt32());
        Assert.Equal("Statistics department", department.GetProperty("name").GetString());
        Assert.Equal(1, department.GetProperty("tickets").GetArrayLength());
        Guid[] availableEventIds = allStatistics.GetProperty("events")
            .EnumerateArray()
            .Select(item => item.GetProperty("eventId").GetGuid())
            .ToArray();
        Assert.Contains(firstEvent.Id.Value, availableEventIds);
        Assert.Contains(secondEvent.Id.Value, availableEventIds);

        using HttpResponseMessage eventResponse = await SendAsAdminAsync(
            HttpMethod.Get,
            $"/api/admin/statistics?eventId={secondEvent.Id.Value:D}");
        using JsonDocument eventBody = await JsonDocument.ParseAsync(await eventResponse.Content.ReadAsStreamAsync());
        JsonElement eventStatistics = eventBody.RootElement.GetProperty("data");
        JsonElement eventDepartment = Assert.Single(eventStatistics.GetProperty("departments").EnumerateArray());
        Assert.Equal(HttpStatusCode.OK, eventResponse.StatusCode);
        Assert.Equal(previousAllocatedSeats + 9, eventStatistics.GetProperty("totalAllocatedQuotaSeats").GetInt32());
        Assert.Equal(5, eventStatistics.GetProperty("allocatedQuotaSeats").GetInt32());
        Assert.Equal(1, eventStatistics.GetProperty("bookedSeats").GetInt32());
        Assert.Equal(1, eventStatistics.GetProperty("verifiedSeats").GetInt32());
        Assert.Equal("2", eventDepartment.GetProperty("tickets")[0].GetProperty("rowLabel").GetString());
        Assert.Equal(1, eventDepartment.GetProperty("tickets")[0].GetProperty("seatNumber").GetInt32());

        using HttpResponseMessage forbiddenResponse =
            await SendAsUserAsync(HttpMethod.Get, "/api/admin/statistics");
        Assert.Equal(HttpStatusCode.Forbidden, forbiddenResponse.StatusCode);

        await using KapeldinerServiceDbContext cleanupContext = await _factory.CreateDbContextAsync();
        cleanupContext.EventItems.RemoveRange(
            await cleanupContext.EventItems
                .Where(item => item.Id == firstEvent.Id || item.Id == secondEvent.Id)
                .ToArrayAsync());
        AuthUser departmentUser = await cleanupContext.AuthUsers.SingleAsync(user => user.Id == departmentId);
        cleanupContext.AuthUsers.Remove(departmentUser);
        await cleanupContext.SaveChangesAsync();
    }

    [Fact]
    public async Task AdministratorCanFilterEmailDeliveryLogByDay()
    {
        await PrepareDatabaseAsync();
        await using (KapeldinerServiceDbContext dbContext = await _factory.CreateDbContextAsync())
        {
            dbContext.EmailDeliveryLogs.Add(new EmailDeliveryLog(
                "Event User",
                "event-user@example.com",
                "Доступ к сервису",
                true,
                DateTime.UtcNow,
                null));
            dbContext.EmailDeliveryLogs.Add(new EmailDeliveryLog(
                "Event User",
                "event-user@example.com",
                "Перенос мероприятия",
                false,
                DateTime.UtcNow,
                "SMTP delivery failed"));
            await dbContext.SaveChangesAsync();
        }

        TimeZoneInfo moscow = TimeZoneInfo.FindSystemTimeZoneById("Europe/Moscow");
        string date = TimeZoneInfo.ConvertTime(
            new DateTimeOffset(DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Utc)),
            moscow).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        using HttpResponseMessage response = await SendAsAdminAsync(
            HttpMethod.Get,
            $"/api/admin/email-delivery-log?date={date}");
        using JsonDocument body = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        JsonElement entries = body.RootElement.GetProperty("data");
        Assert.Equal(2, entries.GetArrayLength());
        Assert.Contains(entries.EnumerateArray(),
            entry => entry.GetProperty("succeeded").GetBoolean());
        Assert.Contains(entries.EnumerateArray(),
            entry => !entry.GetProperty("succeeded").GetBoolean());
    }

    [Fact]
    public async Task AdministratorCanCreateUpdateAndDeleteQuotaTemplates()
    {
        await PrepareDatabaseAsync();
        using HttpResponseMessage createResponse = await SendAsAdminAsync(
            HttpMethod.Post,
            "/api/admin/quota-templates",
            new
            {
                name = $"Template {Guid.NewGuid():N}",
                items = new[] { new { userId = ExistingUserId, availableSeats = 4 } }
            });
        using JsonDocument createBody = await JsonDocument.ParseAsync(await createResponse.Content.ReadAsStreamAsync());
        Guid templateId = createBody.RootElement.GetProperty("data").GetProperty("templateId").GetGuid();

        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);
        Assert.Equal(4, createBody.RootElement.GetProperty("data").GetProperty("items")[0].GetProperty("availableSeats").GetInt32());

        using HttpResponseMessage updateResponse = await SendAsAdminAsync(
            HttpMethod.Put,
            $"/api/admin/quota-templates/{templateId:D}",
            new
            {
                name = "Updated template",
                items = new[] { new { userId = ExistingUserId, availableSeats = 7 } }
            });
        using JsonDocument updateBody = await JsonDocument.ParseAsync(await updateResponse.Content.ReadAsStreamAsync());
        Assert.Equal(HttpStatusCode.OK, updateResponse.StatusCode);
        Assert.Equal("Updated template", updateBody.RootElement.GetProperty("data").GetProperty("name").GetString());
        Assert.Equal(7, updateBody.RootElement.GetProperty("data").GetProperty("items")[0].GetProperty("availableSeats").GetInt32());

        using HttpResponseMessage deleteResponse = await SendAsAdminAsync(
            HttpMethod.Delete,
            $"/api/admin/quota-templates/{templateId:D}");
        Assert.Equal(HttpStatusCode.OK, deleteResponse.StatusCode);
    }

    private async Task PrepareDatabaseAsync()
    {
        _factory.EmailSender.EventQuotaResult = EmailSendResult.Sent;
        _factory.EmailSender.EventCancellationResult = EmailSendResult.Sent;
        _factory.EmailSender.ClearEventQuotaEmails();
        _factory.EmailSender.ClearEventCancellationEmails();
        await _factory.EnsureDatabaseCreatedAsync();
        await using KapeldinerServiceDbContext dbContext = await _factory.CreateDbContextAsync();
        if (!await dbContext.AuthUsers.AnyAsync(user => user.Id == ExistingUserId))
        {
            dbContext.AuthUsers.Add(new AuthUser
            {
                Id = ExistingUserId,
                Login = "event-user",
                NormalizedLogin = "EVENT-USER",
                Name = "Event User",
                Email = "event-user@example.com",
                NormalizedEmail = "EVENT-USER@EXAMPLE.COM",
                PasswordHash = "not-used",
                Role = AuthRoles.User,
                CreatedAtUtc = DateTime.UtcNow
            });
            await dbContext.SaveChangesAsync();
        }
    }

    private Task<HttpResponseMessage> SendAsUserAsync(HttpMethod method, string path) =>
        SendWithRoleAsync(method, path, AuthRoles.User, null);

    private Task<HttpResponseMessage> SendAsAdminAsync(HttpMethod method, string path, object? body = null) =>
        SendWithRoleAsync(method, path, AuthRoles.Administrator, body);

    private async Task<HttpResponseMessage> SendWithRoleAsync(
        HttpMethod method,
        string path,
        string role,
        object? body)
    {
        string? requestToken = null;
        if (method != HttpMethod.Get)
        {
            using var tokenRequest = new HttpRequestMessage(HttpMethod.Get, "/api/auth/csrf");
            tokenRequest.Headers.Add("X-Test-Role", role);
            using HttpResponseMessage tokenResponse = await _client.SendAsync(tokenRequest);
            using JsonDocument tokenBody = await JsonDocument.ParseAsync(await tokenResponse.Content.ReadAsStreamAsync());
            requestToken = tokenBody.RootElement.GetProperty("data").GetProperty("requestToken").GetString();
        }

        using var request = new HttpRequestMessage(method, path)
        {
            Content = body is null ? null : JsonContent.Create(body)
        };
        request.Headers.Add("X-Test-Role", role);
        if (requestToken is not null)
            request.Headers.Add("X-CSRF-TOKEN", requestToken);
        return await _client.SendAsync(request);
    }
}
