using System.Security.Claims;
using EsportsTraining.Application.Accounts;
using EsportsTraining.Domain.Accounts;

namespace EsportsTraining.Api.Accounts;

public sealed class CurrentAccount(IHttpContextAccessor httpContextAccessor, IAccountRepository accounts)
{
    private Task<AccountProfile>? _profile;

    public Task<AccountProfile> GetAsync(CancellationToken cancellationToken) =>
        ResolveAsync(httpContextAccessor.HttpContext?.User ?? new ClaimsPrincipal(), cancellationToken);

    public Task<AccountProfile> ResolveAsync(ClaimsPrincipal principal, CancellationToken cancellationToken)
    {
        if (principal.Identity?.IsAuthenticated != true)
        {
            throw new InvalidOperationException("An authenticated account is required.");
        }
        return _profile ??= accounts.ResolveAsync(
            new ExternalIdentity(
                principal.FindFirst("iss")?.Value ?? string.Empty,
                principal.FindFirst("sub")?.Value ?? string.Empty),
            cancellationToken);
    }
}
