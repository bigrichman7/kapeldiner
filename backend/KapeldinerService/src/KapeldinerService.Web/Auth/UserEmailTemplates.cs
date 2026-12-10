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
            + $"Уведомляем, что мероприятие «{eventTitle}», которое должно было состояться {eventDate}, "
            + "было отменено.\n\n"
            + Signature;
        string htmlBody = $"<p>Здравствуйте, {WebUtility.HtmlEncode(name)}!</p>"
            + "<p>Уведомляем, что мероприятие "
            + $"<strong>«{WebUtility.HtmlEncode(eventTitle)}»,</strong> которое должно было состояться "
            + $"<strong>{WebUtility.HtmlEncode(eventDate)}</strong>, было "
            + "<strong>отменено</strong>.</p>"
            + HtmlSignature;

        return new UserEmailTemplate($"Мероприятие «{subjectTitle}» отменено", body, htmlBody);
    }

    public static UserEmailTemplate EventRescheduled(
        string name,
        string eventTitle,
        DateTimeOffset previousStartAt,
        DateTimeOffset newStartAt,
        int availableSeats)
    {
        string previousDate = previousStartAt.ToString("dd MMMM yyyy 'в' HH:mm", CultureInfo.GetCultureInfo("ru-RU"));
        string newDate = newStartAt.ToString("dd MMMM yyyy 'в' HH:mm", CultureInfo.GetCultureInfo("ru-RU"));
        string subjectTitle = CleanSubject(eventTitle);
        string body = $"Здравствуйте, {name}!\n\n"
            + $"Уведомляем, что мероприятие «{eventTitle}» перенесено с {previousDate} на {newDate}.\n\n"
            + $"Для Вас было выделено {availableSeats} квот.\n\n"
            + "Если Вы уже скачали билеты, вам необходимо сделать это снова по адресу "
            + "https://kapeldiner.kcgumvdspb.ru.\n"
            + "Билеты, распечатанные до изменений, больше недействительны.\n\n"
            + Signature;
        string htmlBody = $"<p>Здравствуйте, {WebUtility.HtmlEncode(name)}!</p>"
            + "<p>Уведомляем, что мероприятие "
            + $"<strong>«{WebUtility.HtmlEncode(eventTitle)}»</strong> перенесено с "
            + $"<strong>{WebUtility.HtmlEncode(previousDate)}</strong> на "
            + $"<strong>{WebUtility.HtmlEncode(newDate)}</strong>.</p>"
            + $"<p>Для Вас было выделено <strong>{availableSeats} квот</strong>.</p>"
            + "<p>Если Вы уже скачали билеты, "
            + "<strong>вам необходимо сделать это снова</strong> по адресу "
            + "<a href=\"https://kapeldiner.kcgumvdspb.ru\">https://kapeldiner.kcgumvdspb.ru</a>.<br>"
            + "Билеты, распечатанные до изменений, больше <strong>недействительны</strong>.</p>"
            + HtmlSignature;

        return new UserEmailTemplate($"Перенос мероприятия «{subjectTitle}»", body, htmlBody);
    }

    public static UserEmailTemplate EventQuotaChanged(
        string name,
        string eventTitle,
        DateTimeOffset startAt,
        int availableSeats)
    {
        string eventDate = startAt.ToString("dd MMMM yyyy 'в' HH:mm", CultureInfo.GetCultureInfo("ru-RU"));
        string subjectTitle = CleanSubject(eventTitle);
        string body = $"Здравствуйте, {name}!\n\n"
            + $"Уведомляем, что количество квот на мероприятие «{eventTitle}», которое состоится {eventDate}, изменилось.\n\n"
            + $"Сейчас для Вас доступно {availableSeats} квот.\n\n"
            + "Бронирование и получение билетов доступно по адресу https://kapeldiner.kcgumvdspb.ru\n\n"
            + Signature;
        string htmlBody = $"<p>Здравствуйте, {WebUtility.HtmlEncode(name)}!</p>"
            + "<p>Уведомляем, что количество квот на мероприятие "
            + $"<strong>«{WebUtility.HtmlEncode(eventTitle)}»</strong>, которое состоится "
            + $"<strong>{WebUtility.HtmlEncode(eventDate)}</strong>, изменилось.</p>"
            + $"<p>Сейчас для Вас доступно <strong>{availableSeats} квот</strong>.</p>"
            + "<p>Бронирование и получение билетов доступно по адресу "
            + "<a href=\"https://kapeldiner.kcgumvdspb.ru\">https://kapeldiner.kcgumvdspb.ru</a>.</p>"
            + HtmlSignature;

        return new UserEmailTemplate($"Количество квот изменено: «{subjectTitle}»", body, htmlBody);
    }

    public static UserEmailTemplate EventAccessRemoved(
        string name,
        string eventTitle,
        DateTimeOffset startAt)
    {
        string eventDate = startAt.ToString("dd MMMM yyyy 'в' HH:mm", CultureInfo.GetCultureInfo("ru-RU"));
        string subjectTitle = CleanSubject(eventTitle);
        string body = $"Здравствуйте, {name}!\n\n"
            + $"Уведомляем, что вы не сможете посетить мероприятие «{eventTitle}», "
            + $"которое должно было состояться {eventDate}.\n\n"
            + Signature;
        string htmlBody = $"<p>Здравствуйте, {WebUtility.HtmlEncode(name)}!</p>"
            + "<p><strong>Уведомляем, что вы не сможете посетить мероприятие</strong> "
            + $"<strong>«{WebUtility.HtmlEncode(eventTitle)}»</strong>, которое должно было состояться "
            + $"<strong>{WebUtility.HtmlEncode(eventDate)}</strong>.</p>"
            + HtmlSignature;

        return new UserEmailTemplate($"Квота на мероприятие «{subjectTitle}» отменена", body, htmlBody);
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
