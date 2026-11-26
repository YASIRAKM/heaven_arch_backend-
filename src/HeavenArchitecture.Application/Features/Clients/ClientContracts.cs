using FluentValidation;
using HeavenArchitecture.Application.Common;
using HeavenArchitecture.Domain.Entities;

namespace HeavenArchitecture.Application.Features.Clients;

public sealed record ClientDto(
    Guid Id,
    string Name,
    string? Place,
    string? Phone,
    string? Email,
    string? Notes,
    bool IsArchived,
    int ProjectCount,
    DateTime CreatedAtUtc,
    DateTime UpdatedAtUtc);

public sealed record ClientRequest(string Name, string? Place, string? Phone, string? Email, string? Notes);

public sealed class ClientListQuery : PagingQuery
{
    public string? Search { get; set; }
    public bool IncludeArchived { get; set; }
}

public sealed class ClientRequestValidator : AbstractValidator<ClientRequest>
{
    public ClientRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Place).MaximumLength(200);
        RuleFor(x => x.Phone).MaximumLength(50);
        RuleFor(x => x.Email).EmailAddress().MaximumLength(256).When(x => !string.IsNullOrWhiteSpace(x.Email));
        RuleFor(x => x.Notes).MaximumLength(2000);
    }
}

public static class ClientMapper
{
    public static ClientDto ToDto(this Client c, int projectCount) => new(
        c.Id, c.Name, c.Place, c.Phone, c.Email, c.Notes, c.IsArchived, projectCount, c.CreatedAtUtc, c.UpdatedAtUtc);

    public static void Apply(this Client c, ClientRequest r)
    {
        c.Name = r.Name.Trim();
        c.Place = r.Place?.Trim();
        c.Phone = r.Phone?.Trim();
        c.Email = string.IsNullOrWhiteSpace(r.Email) ? null : r.Email.Trim().ToLowerInvariant();
        c.Notes = r.Notes?.Trim();
    }
}
