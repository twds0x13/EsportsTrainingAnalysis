using EsportsTraining.Domain.Accounts;
using EsportsTraining.Infrastructure.Accounts;
using Xunit;

namespace EsportsTraining.Integration.Tests.Accounts;

public sealed class AccountRepositoryTests
{
    [Fact]
    public async Task Concurrent_first_access_creates_one_mapping_and_no_orphan_accounts()
    {
        await using var database = await PostgreSqlTestDatabase.CreateAsync();
        var repository = new PostgreSqlAccountRepository(database.DataSource);
        var identity = new ExternalIdentity("https://issuer.example/", "user");
        var profiles = await Task.WhenAll(Enumerable.Range(0, 12)
            .Select(_ => repository.ResolveAsync(identity, CancellationToken.None)));
        Assert.Single(profiles.Select(item => item.AccountId).Distinct());
        Assert.NotEqual(Guid.Empty, profiles[0].AccountId);
        Assert.All(profiles, item => Assert.Equal("玩家", item.Nickname));
        Assert.Equal(1, await database.CountAsync("accounts"));
        Assert.Equal(1, await database.CountAsync("external_identities"));
    }

    [Fact]
    public async Task Issuer_and_subject_jointly_identify_accounts_with_exact_case()
    {
        await using var database = await PostgreSqlTestDatabase.CreateAsync();
        var repository = new PostgreSqlAccountRepository(database.DataSource);
        var identities = new[]
        {
            new ExternalIdentity("https://first.example", "user"),
            new ExternalIdentity("https://second.example", "user"),
            new ExternalIdentity("https://first.example", "User")
        };
        var profiles = await Task.WhenAll(identities.Select(identity => repository.ResolveAsync(identity, CancellationToken.None)));
        Assert.Equal(3, profiles.Select(item => item.AccountId).Distinct().Count());
        var replay = await repository.ResolveAsync(identities[0], CancellationToken.None);
        Assert.Equal(profiles[0].AccountId, replay.AccountId);
        Assert.All(profiles, item => Assert.Null(item.NicknameUpdatedAtUtc));
    }

    [Fact]
    public async Task Duplicate_nicknames_are_allowed_and_changes_do_not_change_identity()
    {
        await using var database = await PostgreSqlTestDatabase.CreateAsync();
        var repository = new PostgreSqlAccountRepository(database.DataSource);
        var firstIdentity = new ExternalIdentity("issuer", "first");
        var first = await repository.ResolveAsync(firstIdentity, CancellationToken.None);
        var second = await repository.ResolveAsync(new ExternalIdentity("issuer", "second"), CancellationToken.None);
        const string name = "玩家 ' 😀";
        foreach (var profile in new[] { first, second })
        {
            var updated = await repository.UpdateNicknameAsync(profile.AccountId, PublicNickname.Create(name), CancellationToken.None);
            Assert.True(updated.Updated);
            Assert.Equal(profile.AccountId, updated.Profile.AccountId);
            Assert.Equal(name, updated.Profile.Nickname);
            Assert.NotNull(updated.Profile.NicknameUpdatedAtUtc);
        }
        var resolved = await repository.ResolveAsync(firstIdentity, CancellationToken.None);
        Assert.Equal(first.AccountId, resolved.AccountId);
        Assert.Equal(name, resolved.Nickname);
    }

    [Fact]
    public async Task Cooldown_is_shared_across_repository_instances_and_failed_updates_do_not_extend_it()
    {
        await using var database = await PostgreSqlTestDatabase.CreateAsync();
        var repository = new PostgreSqlAccountRepository(database.DataSource);
        var profile = await repository.ResolveAsync(new ExternalIdentity("issuer", "user"), CancellationToken.None);
        var first = await repository.UpdateNicknameAsync(profile.AccountId, PublicNickname.Create("first"), CancellationToken.None);
        var otherInstance = new PostgreSqlAccountRepository(database.DataSource);
        var blocked = await otherInstance.UpdateNicknameAsync(profile.AccountId, PublicNickname.Create("second"), CancellationToken.None);
        Assert.False(blocked.Updated);
        Assert.InRange(blocked.RetryAfterSeconds!.Value, 1, 30);
        Assert.Equal(first.Profile, blocked.Profile);
        await database.ExecuteAsync("UPDATE accounts SET nickname_updated_at_utc = clock_timestamp() - interval '30 seconds';");
        var next = await otherInstance.UpdateNicknameAsync(profile.AccountId, PublicNickname.Create("second"), CancellationToken.None);
        Assert.True(next.Updated);
        Assert.Equal("second", next.Profile.Nickname);
    }

    [Fact]
    public async Task Concurrent_nickname_changes_allow_only_one_success()
    {
        await using var database = await PostgreSqlTestDatabase.CreateAsync();
        var repository = new PostgreSqlAccountRepository(database.DataSource);
        var profile = await repository.ResolveAsync(new ExternalIdentity("issuer", "user"), CancellationToken.None);
        var outcomes = await Task.WhenAll(Enumerable.Range(0, 12).Select(index =>
            repository.UpdateNicknameAsync(profile.AccountId, PublicNickname.Create($"name-{index}"), CancellationToken.None)));
        var winner = Assert.Single(outcomes, item => item.Updated);
        Assert.All(outcomes.Where(item => !item.Updated), item => Assert.Equal(winner.Profile, item.Profile));
        var replay = await repository.UpdateNicknameAsync(profile.AccountId, PublicNickname.Create(winner.Profile.Nickname), CancellationToken.None);
        Assert.False(replay.Updated);
    }
}
