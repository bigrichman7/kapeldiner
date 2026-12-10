using KapeldinerService.Domain.Events;
using KapeldinerService.Infrastructure.Postgres;
using KapeldinerService.Infrastructure.Postgres.Authentication;
using KapeldinerService.Web.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace KapeldinerService.Web.Controllers;

[ApiController]
[Route("api/admin/quota-templates")]
[Authorize(Policy = "AdministratorOnly")]
public sealed class QuotaTemplatesController(
    IDbContextFactory<KapeldinerServiceDbContext> contextFactory) : ControllerBase
{
    private const int MaximumQuotaSeats = 643;

    [HttpGet]
    public async Task<IActionResult> GetTemplates(CancellationToken cancellationToken)
    {
        await using KapeldinerServiceDbContext dbContext =
            await contextFactory.CreateDbContextAsync(cancellationToken);
        QuotaTemplate[] templates = await dbContext.QuotaTemplates
            .AsNoTracking()
            .Include(template => template.Items)
            .OrderBy(template => template.Name)
            .ToArrayAsync(cancellationToken);

        Guid[] userIds = templates.SelectMany(template => template.Items)
            .Select(item => item.UserId)
            .Distinct()
            .ToArray();
        Dictionary<Guid, AuthUser> users = await dbContext.AuthUsers
            .AsNoTracking()
            .Where(user => userIds.Contains(user.Id))
            .ToDictionaryAsync(user => user.Id, cancellationToken);

        QuotaTemplateResponse[] response = templates
            .Select(template => ToResponse(template, users))
            .ToArray();
        return Ok(ApiResponse.Ok(response));
    }

    [HttpPost]
    public async Task<IActionResult> CreateTemplate(
        [FromBody] SaveQuotaTemplateRequest request,
        CancellationToken cancellationToken)
    {
        IActionResult? validation = await ValidateRequestAsync(request, null, cancellationToken);
        if (validation is not null)
            return validation;

        await using KapeldinerServiceDbContext dbContext =
            await contextFactory.CreateDbContextAsync(cancellationToken);
        var template = new QuotaTemplate(Guid.NewGuid(), request.Name!.Trim());
        template.ReplaceItems(request.Items!.Select(item =>
            new QuotaTemplateItem(template.Id, item.UserId, item.AvailableSeats)));
        dbContext.QuotaTemplates.Add(template);
        await dbContext.SaveChangesAsync(cancellationToken);

        return Created(
            new Uri($"/api/admin/quota-templates/{template.Id:D}", UriKind.Relative),
            ApiResponse.Ok(await LoadTemplateAsync(template.Id, cancellationToken)));
    }

    [HttpPut("{templateId:guid}")]
    public async Task<IActionResult> UpdateTemplate(
        Guid templateId,
        [FromBody] SaveQuotaTemplateRequest request,
        CancellationToken cancellationToken)
    {
        IActionResult? validation = await ValidateRequestAsync(request, templateId, cancellationToken);
        if (validation is not null)
            return validation;

        await using KapeldinerServiceDbContext dbContext =
            await contextFactory.CreateDbContextAsync(cancellationToken);
        QuotaTemplate? template = await dbContext.QuotaTemplates
            .Include(item => item.Items)
            .SingleOrDefaultAsync(item => item.Id == templateId, cancellationToken);
        if (template is null)
            return NotFound(ApiResponse.Failure<object>("TEMPLATE_NOT_FOUND", "Шаблон не найден."));

        template.Rename(request.Name!.Trim());
        foreach (QuotaTemplateItem oldItem in template.Items.ToArray())
            dbContext.QuotaTemplateItems.Remove(oldItem);
        template.ReplaceItems([]);
        template.ReplaceItems(request.Items!.Select(item =>
            new QuotaTemplateItem(template.Id, item.UserId, item.AvailableSeats)));
        foreach (QuotaTemplateItem newItem in template.Items)
            dbContext.QuotaTemplateItems.Add(newItem);
        await dbContext.SaveChangesAsync(cancellationToken);
        return Ok(ApiResponse.Ok(await LoadTemplateAsync(template.Id, cancellationToken)));
    }

    [HttpDelete("{templateId:guid}")]
    public async Task<IActionResult> DeleteTemplate(Guid templateId, CancellationToken cancellationToken)
    {
        await using KapeldinerServiceDbContext dbContext =
            await contextFactory.CreateDbContextAsync(cancellationToken);
        QuotaTemplate? template = await dbContext.QuotaTemplates
            .SingleOrDefaultAsync(item => item.Id == templateId, cancellationToken);
        if (template is null)
            return NotFound(ApiResponse.Failure<object>("TEMPLATE_NOT_FOUND", "Шаблон не найден."));
        dbContext.QuotaTemplates.Remove(template);
        await dbContext.SaveChangesAsync(cancellationToken);
        return Ok(ApiResponse.Ok(new { deleted = true }));
    }

    private async Task<IActionResult?> ValidateRequestAsync(
        SaveQuotaTemplateRequest request,
        Guid? templateId,
        CancellationToken cancellationToken)
    {
        Dictionary<string, string[]> fields = new(StringComparer.Ordinal);
        if (string.IsNullOrWhiteSpace(request.Name) || request.Name.Trim().Length > 100)
            fields["name"] = ["Название шаблона должно содержать от 1 до 100 символов."];
        if (request.Items is null || request.Items.Count == 0)
            fields["items"] = ["Добавьте хотя бы одного пользователя в шаблон."];

        if (request.Items is not null)
        {
            if (request.Items.GroupBy(item => item.UserId).Any(group => group.Count() > 1))
                fields["items"] = ["Пользователь может встречаться в шаблоне только один раз."];
            if (request.Items.Any(item => item.AvailableSeats is < 1 or > MaximumQuotaSeats))
                fields["items"] = [$"Количество квот должно быть от 1 до {MaximumQuotaSeats} мест."];
        }

        if (fields.Count > 0)
            return BadRequest(ApiResponse.Failure<object>("VALIDATION_FAILED", "Проверьте данные шаблона.", fields));

        await using KapeldinerServiceDbContext dbContext =
            await contextFactory.CreateDbContextAsync(cancellationToken);
        string normalizedName = request.Name!.Trim();
        bool duplicateName = await dbContext.QuotaTemplates
            .AnyAsync(template => template.Name == normalizedName && template.Id != (templateId ?? Guid.Empty),
                cancellationToken);
        if (duplicateName)
            fields["name"] = ["Шаблон с таким названием уже существует."];

        Guid[] missingUserIds = request.Items!
            .Select(item => item.UserId)
            .Where(userId => userId != Guid.Empty)
            .Except(await dbContext.AuthUsers
                .Where(user => user.Role == AuthRoles.User)
                .Select(user => user.Id)
                .ToArrayAsync(cancellationToken))
            .ToArray();
        if (missingUserIds.Length > 0)
            fields["items"] = ["В шаблон добавлены несуществующие пользователи."];

        return fields.Count > 0
            ? BadRequest(ApiResponse.Failure<object>("VALIDATION_FAILED", "Проверьте данные шаблона.", fields))
            : null;
    }

    private async Task<QuotaTemplateResponse?> LoadTemplateAsync(
        Guid templateId,
        CancellationToken cancellationToken)
    {
        await using KapeldinerServiceDbContext dbContext =
            await contextFactory.CreateDbContextAsync(cancellationToken);
        QuotaTemplate? template = await dbContext.QuotaTemplates
            .AsNoTracking()
            .Include(item => item.Items)
            .SingleOrDefaultAsync(item => item.Id == templateId, cancellationToken);
        if (template is null)
            return null;
        Guid[] ids = template.Items.Select(item => item.UserId).ToArray();
        Dictionary<Guid, AuthUser> users = await dbContext.AuthUsers
            .AsNoTracking()
            .Where(user => ids.Contains(user.Id))
            .ToDictionaryAsync(user => user.Id, cancellationToken);
        return ToResponse(template, users);
    }

    private static QuotaTemplateResponse ToResponse(
        QuotaTemplate template,
        IReadOnlyDictionary<Guid, AuthUser> users) =>
        new(
            template.Id,
            template.Name,
            template.Items
                .Select(item => new QuotaTemplateItemResponse(
                    item.UserId,
                    users.GetValueOrDefault(item.UserId)?.Name,
                    users.GetValueOrDefault(item.UserId)?.Login,
                    item.AvailableSeats))
                .OrderBy(item => item.Name, StringComparer.Ordinal)
                .ToArray());

    public sealed record SaveQuotaTemplateRequest(
        string? Name,
        IReadOnlyList<QuotaTemplateItemRequest>? Items);

    public sealed record QuotaTemplateItemRequest(Guid UserId, int AvailableSeats);

    public sealed record QuotaTemplateResponse(
        Guid TemplateId,
        string Name,
        IReadOnlyList<QuotaTemplateItemResponse> Items);

    public sealed record QuotaTemplateItemResponse(
        Guid UserId,
        string? Name,
        string? Login,
        int AvailableSeats);
}
