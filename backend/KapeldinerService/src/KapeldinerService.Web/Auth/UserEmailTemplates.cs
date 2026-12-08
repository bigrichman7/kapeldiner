using System.Globalization;
using System.Net;

namespace KapeldinerService.Web.Auth;

internal sealed record UserEmailTemplate(string Subject, string Body, string? HtmlBody = null);

internal static class UserEmailTemplates
{
    private const string Signature =
        "С уважением,\n"
        + "Культурный центр ГУ МВД России по г. Санкт-Петербургу и Ленинградской области.\n"
        + "Тел. +7 (812) 573-25-26";

    public static UserEmailTemplate Credentials(string name, string login, string password)
    {
        string body = $"Здравствуйте, {name}!\n\n"
            + "Для Вас открыт доступ в сервис бронирования билетов на мероприятия "
            + "Культурного центра ГУ МВД России по г. Санкт-Петербургу и Ленинградской области.\n\n"
            + "Данные для входа:\n"
            + $"Логин: {login}\n"
            + $"Пароль: {password}\n"
            + "Вы сможете изменить пароль после входа в учетную запись.\n\n"
            + "Для входа воспользуйтесь ссылкой https://kapeldiner.kcgumvdspb.ru/.\n"
            + "За исключением ведомственной сети вы можете пользоваться сервисом с любого устройства.\n\n"
            + Signature;

        string htmlBody = $"<p>Здравствуйте, {WebUtility.HtmlEncode(name)}!</p>"
            + "<p>Для Вас открыт доступ в сервис бронирования билетов на мероприятия "
            + "Культурного центра ГУ МВД России по г. Санкт-Петербургу и Ленинградской области.</p>"
            + "<p>Данные для входа:<br>"
            + $"Логин: {WebUtility.HtmlEncode(login)}<br>"
            + $"Пароль: {WebUtility.HtmlEncode(password)}<br>"
            + "Вы сможете изменить пароль после входа в учетную запись.</p>"
            + "<p>Для входа воспользуйтесь ссылкой "
            + "<a href=\"https://kapeldiner.kcgumvdspb.ru/\">https://kapeldiner.kcgumvdspb.ru/</a>.<br>"
            + "За исключением ведомственной сети вы можете пользоваться сервисом с любого устройства.</p>"
            + HtmlSignature;

        return new UserEmailTemplate("Доступ к сервису бронирования билетов", body, htmlBody);
    }

    public static UserEmailTemplate EventCancelled(
        string name,
        string eventTitle,
        DateTimeOffset startAt)
    {
        string eventDate = startAt.ToString("dd MMMM yyyy 'в' HH:mm", CultureInfo.GetCultureInfo("ru-RU"));
        string subjectTitle = CleanSubject(eventTitle);
        string body = $"Здравствуйте, {name}!\n\n"
            + $"К сожалению, мероприятие «{eventTitle}» должно было состояться {eventDate}, но было отменено.\n\n"
            + Signature;
        string htmlBody = $"<p>Здравствуйте, {WebUtility.HtmlEncode(name)}!</p>"
            + "<p>К сожалению, мероприятие "
            + $"<strong>«{WebUtility.HtmlEncode(eventTitle)}»</strong> должно было состояться "
            + $"{WebUtility.HtmlEncode(eventDate)}, но было отменено.</p>"
            + HtmlSignature;

        return new UserEmailTemplate($"Мероприятие «{subjectTitle}» отменено", body, htmlBody);
    }

    public static UserEmailTemplate EventQuota(
        string name,
        string eventTitle,
        DateTimeOffset startAt,
        int availableSeats,
        string? publicBaseUrl)
    {
        string eventDate = startAt.ToString("dd.MM.yyyy 'в' HH:mm", CultureInfo.GetCultureInfo("ru-RU"));
        string subjectTitle = CleanSubject(eventTitle);
        string siteLink = string.IsNullOrWhiteSpace(publicBaseUrl)
            ? string.Empty
            : $"Забронировать места можно на сайте: {publicBaseUrl.TrimEnd('/')}\n\n";
        string body = $"Здравствуйте, {name}!\n\n"
            + $"Опубликовано новое мероприятие «{eventTitle}», которое состоится {eventDate}.\n"
            + $"Для вас выделено мест: {availableSeats}.\n\n"
            + siteLink
            + Signature;

        string encodedEventDetails = $"«{WebUtility.HtmlEncode(eventTitle)}», которое состоится "
            + WebUtility.HtmlEncode(eventDate);
        string encodedSiteLink = string.IsNullOrWhiteSpace(publicBaseUrl)
            ? string.Empty
            : $"Забронировать места можно на сайте: <a href=\"{WebUtility.HtmlEncode(publicBaseUrl.TrimEnd('/'))}\">"
                + $"{WebUtility.HtmlEncode(publicBaseUrl.TrimEnd('/'))}</a><br><br>";
        string htmlBody = $"<p>Здравствуйте, {WebUtility.HtmlEncode(name)}!</p>"
            + $"<p>Опубликовано новое мероприятие <strong>{encodedEventDetails}</strong>.</p>"
            + $"<p>Для вас выделено мест: <strong>{availableSeats}</strong>.</p>"
            + encodedSiteLink
            + HtmlSignature;

        return new UserEmailTemplate($"«{subjectTitle}» — ваша квота", body, htmlBody);
    }

    public static UserEmailTemplate Tickets(string name, string eventTitle)
    {
        string subjectTitle = CleanSubject(eventTitle);
        string body = $"Здравствуйте, {name}!\n\n"
            + $"Во вложении ваши билеты на мероприятие «{eventTitle}».\n\n"
            + Signature;
        string htmlBody = $"<p>Здравствуйте, {WebUtility.HtmlEncode(name)}!</p>"
            + $"<p>Во вложении ваши билеты на мероприятие "
            + $"<strong style=\"color: #000000\">«{WebUtility.HtmlEncode(eventTitle)}»</strong>.</p>"
            + HtmlSignature;

        return new UserEmailTemplate($"Билеты на «{subjectTitle}»", body, htmlBody);
    }

    private static string CleanSubject(string value) =>
        value.Replace('\r', ' ').Replace('\n', ' ');

    private static string HtmlSignature =>
        "<p>С уважением,<br>"
        + "Культурный центр ГУ МВД России по г. Санкт-Петербургу и Ленинградской области.<br>"
        + "Тел. +7 (812) 573-25-26</p>";
}
