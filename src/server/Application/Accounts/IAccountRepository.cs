using EsportsTraining.Domain.Accounts;

namespace EsportsTraining.Application.Accounts;

public sealed record AccountProfile(
    Guid AccountId,
    string Nickname,
    DateTimeOffset? NicknameUpdatedAtUtc);

public sealed record UpdateNicknameOutcome(AccountProfile Profile, int? RetryAfterSeconds)
{
    public bool Updated => RetryAfterSeconds is null;
}

public interface IAccountRepository
{
    Task<AccountProfile> ResolveAsync(ExternalIdentity identity, CancellationToken cancellationToken);

    Task<UpdateNicknameOutcome> UpdateNicknameAsync(
        Guid accountId,
        PublicNickname nickname,
        CancellationToken cancellationToken);
}
