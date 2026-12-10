using KapeldinerService.Web.Auth;
using Microsoft.Extensions.Configuration;

namespace KapeldinerService.Tests.Api;

public sealed class UserEmailSenderTests
{
    [Fact]
    public void CredentialsEmailUsesRequestedCopyAndSignature()
    {
        UserEmailTemplate template = UserEmailTemplates.Credentials("Иван Иванов", "ivan", "secret");

        Assert.Equal("Доступ к сервису бронирования билетов", template.Subject);
        Assert.Contains("Здравствуйте, Иван Иванов!", template.Body, StringComparison.Ordinal);
        Assert.Contains("Логин: ivan\nПароль: secret", template.Body, StringComparison.Ordinal);
        Assert.Contains("https://kapeldiner.kcgumvdspb.ru/.", template.Body, StringComparison.Ordinal);
        Assert.Contains(
            "<a href=\"https://kapeldiner.kcgumvdspb.ru/\">https://kapeldiner.kcgumvdspb.ru/</a>",
            template.HtmlBody,
            StringComparison.Ordinal);
        Assert.Contains(
            "За исключением ведомственной сети вы можете пользоваться сервисом с любого устройства.",
            template.Body,
            StringComparison.Ordinal);
        Assert.Contains(
            "Культурный центр ГУ МВД России по г. Санкт-Петербургу и Ленинградской области.",
            template.Body,
            StringComparison.Ordinal);
        Assert.Contains("Тел. +7 (812) 573-25-26", template.Body, StringComparison.Ordinal);
    }

    [Fact]
    public void EventCancellationEmailHighlightsTitleAndIncludesOnlyScheduledStartAndSignature()
    {
        UserEmailTemplate template = UserEmailTemplates.EventCancelled(
            "Иван Иванов",
            "Вечер музыки",
            new DateTimeOffset(2026, 12, 10, 18, 30, 0, TimeSpan.FromHours(3)));

        Assert.Equal("Мероприятие «Вечер музыки» отменено", template.Subject);
        Assert.Contains(
            "Уведомляем, что мероприятие «Вечер музыки», которое должно было состояться "
                + "10 декабря 2026 в 18:30, было отменено.",
            template.Body,
            StringComparison.Ordinal);
        Assert.DoesNotContain("закончиться", template.Body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("время московское", template.Body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Описание:", template.Body, StringComparison.Ordinal);
        Assert.DoesNotContain("квота", template.Body, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(
            "<strong>«Вечер музыки»,</strong> которое должно было состояться "
                + "<strong>10 декабря 2026 в 18:30</strong>, было <strong>отменено</strong>",
            template.HtmlBody,
            StringComparison.Ordinal);
        Assert.Contains("Тел. +7 (812) 573-25-26", template.Body, StringComparison.Ordinal);
    }

    [Fact]
    public void EventRescheduledEmailHighlightsChangedDetailsQuotaAndTicketWarning()
    {
        UserEmailTemplate template = UserEmailTemplates.EventRescheduled(
            "Иван Иванов",
            "Вечер музыки",
            new DateTimeOffset(2026, 12, 10, 18, 30, 0, TimeSpan.FromHours(3)),
            new DateTimeOffset(2026, 12, 12, 19, 0, 0, TimeSpan.FromHours(3)),
            4);

        Assert.Equal("Перенос мероприятия «Вечер музыки»", template.Subject);
        Assert.Contains(
            "перенесено с 10 декабря 2026 в 18:30 на 12 декабря 2026 в 19:00",
            template.Body,
            StringComparison.Ordinal);
        Assert.Contains("Для Вас было выделено 4 квот.", template.Body, StringComparison.Ordinal);
        Assert.Contains(
            "<strong>«Вечер музыки»</strong> перенесено с "
                + "<strong>10 декабря 2026 в 18:30</strong> на <strong>12 декабря 2026 в 19:00</strong>",
            template.HtmlBody,
            StringComparison.Ordinal);
        Assert.Contains("<strong>4 квот</strong>", template.HtmlBody, StringComparison.Ordinal);
        Assert.Contains("<strong>вам необходимо сделать это снова</strong>", template.HtmlBody, StringComparison.Ordinal);
        Assert.Contains("<strong>недействительны</strong>", template.HtmlBody, StringComparison.Ordinal);
        Assert.Contains("Тел. +7 (812) 573-25-26", template.Body, StringComparison.Ordinal);
    }

    [Fact]
    public void EventQuotaChangedEmailHighlightsEventDateAndNewQuota()
    {
        UserEmailTemplate template = UserEmailTemplates.EventQuotaChanged(
            "Иван Иванов",
            "Вечер музыки",
            new DateTimeOffset(2026, 12, 10, 18, 30, 0, TimeSpan.FromHours(3)),
            6);

        Assert.Contains(
            "мероприятие «Вечер музыки», которое состоится 10 декабря 2026 в 18:30",
            template.Body,
            StringComparison.Ordinal);
        Assert.Contains("Сейчас для Вас доступно 6 квот.", template.Body, StringComparison.Ordinal);
        Assert.Contains("<strong>«Вечер музыки»</strong>", template.HtmlBody, StringComparison.Ordinal);
        Assert.Contains("<strong>10 декабря 2026 в 18:30</strong>", template.HtmlBody, StringComparison.Ordinal);
        Assert.Contains("<strong>6 квот</strong>", template.HtmlBody, StringComparison.Ordinal);
    }

    [Fact]
    public void EventAccessRemovedEmailHighlightsNotAllowedTitleAndDate()
    {
        UserEmailTemplate template = UserEmailTemplates.EventAccessRemoved(
            "Иван Иванов",
            "Вечер музыки",
            new DateTimeOffset(2026, 12, 10, 18, 30, 0, TimeSpan.FromHours(3)));

        Assert.Contains("вы не сможете посетить мероприятие «Вечер музыки»", template.Body, StringComparison.Ordinal);
        Assert.Contains("10 декабря 2026 в 18:30", template.Body, StringComparison.Ordinal);
        Assert.Contains("<strong>Уведомляем, что вы не сможете посетить мероприятие</strong>", template.HtmlBody, StringComparison.Ordinal);
        Assert.Contains("<strong>«Вечер музыки»</strong>", template.HtmlBody, StringComparison.Ordinal);
        Assert.Contains("<strong>10 декабря 2026 в 18:30</strong>", template.HtmlBody, StringComparison.Ordinal);
    }

    [Fact]
    public void EventQuotaEmailBoldlyHighlightsEventAndSeatCountAndUsesRequestedSubject()
    {
        UserEmailTemplate template = UserEmailTemplates.EventQuota(
            "Иван Иванов",
            "Вечер музыки",
            new DateTimeOffset(2026, 10, 20, 18, 30, 0, TimeSpan.FromHours(3)),
            4,
            "https://kapeldiner.kcgumvdspb.ru/");

        Assert.Equal("«Вечер музыки» — ваша квота", template.Subject);
        Assert.DoesNotContain("Новое мероприятие", template.Subject, StringComparison.Ordinal);
        Assert.Contains("20.10.2026 в 18:30", template.Body, StringComparison.Ordinal);
        Assert.DoesNotContain("время московское", template.Body, StringComparison.Ordinal);
        Assert.Contains(
            "<strong>«Вечер музыки», которое состоится 20.10.2026 в 18:30</strong>",
            template.HtmlBody,
            StringComparison.Ordinal);
        Assert.Contains("Для вас выделено мест: <strong>4</strong>", template.HtmlBody, StringComparison.Ordinal);
        Assert.Contains("Тел. +7 (812) 573-25-26", template.Body, StringComparison.Ordinal);
    }

    [Fact]
    public void TicketEmailUsesRequestedSubjectHighlightsTitleAndIncludesSignature()
    {
        UserEmailTemplate template = UserEmailTemplates.Tickets("Иван Иванов", "Вечер музыки");

        Assert.Equal("Билеты на «Вечер музыки»", template.Subject);
        Assert.DoesNotContain("мероприятие", template.Subject, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(
            "<strong style=\"color: #000000\">«Вечер музыки»</strong>",
            template.HtmlBody,
            StringComparison.Ordinal);
        Assert.Contains(
            "Культурный центр ГУ МВД России по г. Санкт-Петербургу и Ленинградской области.",
            template.Body,
            StringComparison.Ordinal);
        Assert.Contains("Тел. +7 (812) 573-25-26", template.Body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task MissingSmtpConfigurationIsReportedWithoutAttemptingDelivery()
    {
        var sender = new SmtpUserEmailSender(new ConfigurationBuilder().Build());

        EmailSendResult result = await sender.SendCredentialsAsync(
            "user@example.com",
            "Test User",
            "test-user",
            "a-generated-password",
            CancellationToken.None);

        Assert.Equal(EmailSendResult.NotConfigured, result);
    }

    [Fact]
    public async Task MissingSmtpConfigurationIsReportedForPasswordReset()
    {
        var sender = new SmtpUserEmailSender(new ConfigurationBuilder().Build());

        EmailSendResult result = await sender.SendPasswordResetAsync(
            "user@example.com",
            "Test User",
            "a-generated-password",
            CancellationToken.None);

        Assert.Equal(EmailSendResult.NotConfigured, result);
    }

    [Fact]
    public async Task EventQuotaEmailUsesExistingSmtpConfiguration()
    {
        var sender = new SmtpUserEmailSender(new ConfigurationBuilder().Build());

        EmailSendResult result = await sender.SendEventQuotaAsync(
            "user@example.com",
            "Test User",
            "Test event",
            new DateTimeOffset(2026, 10, 20, 18, 30, 0, TimeSpan.FromHours(3)),
            4,
            CancellationToken.None);

        Assert.Equal(EmailSendResult.NotConfigured, result);
    }

    [Fact]
    public async Task EventCancellationEmailUsesExistingSmtpConfiguration()
    {
        var sender = new SmtpUserEmailSender(new ConfigurationBuilder().Build());

        EmailSendResult result = await sender.SendEventCancelledAsync(
            "user@example.com",
            "Test User",
            "Test event",
            "Event description",
            new DateTimeOffset(2026, 10, 20, 18, 30, 0, TimeSpan.FromHours(3)),
            new DateTimeOffset(2026, 10, 20, 20, 30, 0, TimeSpan.FromHours(3)),
            4,
            CancellationToken.None);

        Assert.Equal(EmailSendResult.NotConfigured, result);
    }

    [Fact]
    public async Task TicketEmailUsesExistingSmtpConfiguration()
    {
        var sender = new SmtpUserEmailSender(new ConfigurationBuilder().Build());

        EmailSendResult result = await sender.SendTicketsAsync(
            "user@example.com",
            "Test User",
            "Test event",
            "%PDF-test"u8.ToArray(),
            CancellationToken.None);

        Assert.Equal(EmailSendResult.NotConfigured, result);
    }
}
