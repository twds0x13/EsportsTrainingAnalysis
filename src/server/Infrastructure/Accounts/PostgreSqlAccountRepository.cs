using EsportsTraining.Application.Accounts;
using EsportsTraining.Domain.Accounts;
using Npgsql;

namespace EsportsTraining.Infrastructure.Accounts;

public sealed class PostgreSqlAccountRepository(NpgsqlDataSource dataSource) : IAccountRepository
{
    public async Task<AccountProfile> ResolveAsync(ExternalIdentity identity, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var existing = await FindAsync(connection, identity, cancellationToken);
        if (existing is not null)
        {
            return existing;
        }

        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        var accountId = Guid.NewGuid();
        await using (var account = new NpgsqlCommand("""
            INSERT INTO accounts (account_id, nickname)
            VALUES (@account_id, @nickname);
            """, connection, transaction))
        {
            account.Parameters.AddWithValue("account_id", accountId);
            account.Parameters.AddWithValue("nickname", PublicNickname.DefaultValue);
            await account.ExecuteNonQueryAsync(cancellationToken);
        }

        await using var mapping = new NpgsqlCommand("""
            INSERT INTO external_identities (issuer, subject, account_id)
            VALUES (@issuer, @subject, @account_id)
            ON CONFLICT (issuer, subject) DO NOTHING
            RETURNING account_id;
            """, connection, transaction);
        mapping.Parameters.AddWithValue("issuer", identity.Issuer);
        mapping.Parameters.AddWithValue("subject", identity.Subject);
        mapping.Parameters.AddWithValue("account_id", accountId);
        if (await mapping.ExecuteScalarAsync(cancellationToken) is not null)
        {
            await transaction.CommitAsync(cancellationToken);
            return new AccountProfile(accountId, PublicNickname.DefaultValue, null);
        }

        // A concurrent request created the mapping. Roll back the unused account too.
        await transaction.RollbackAsync(cancellationToken);
        return await FindAsync(connection, identity, cancellationToken)
            ?? throw new InvalidOperationException("The external identity mapping disappeared during account creation.");
    }

    public async Task<UpdateNicknameOutcome> UpdateNicknameAsync(
        Guid accountId,
        PublicNickname nickname,
        CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using (var update = new NpgsqlCommand("""
            UPDATE accounts
            SET nickname = @nickname, nickname_updated_at_utc = clock_timestamp()
            WHERE account_id = @account_id
              AND (nickname_updated_at_utc IS NULL OR
                   nickname_updated_at_utc <= clock_timestamp() - @interval)
            RETURNING account_id, nickname, nickname_updated_at_utc;
            """, connection))
        {
            update.Parameters.AddWithValue("account_id", accountId);
            update.Parameters.AddWithValue("nickname", nickname.Value);
            update.Parameters.AddWithValue("interval", TimeSpan.FromSeconds(PublicNickname.MinimumUpdateIntervalSeconds));
            await using var reader = await update.ExecuteReaderAsync(cancellationToken);
            if (await reader.ReadAsync(cancellationToken))
            {
                return new UpdateNicknameOutcome(ReadProfile(reader), null);
            }
        }

        await using var lookup = new NpgsqlCommand("""
            SELECT account_id, nickname, nickname_updated_at_utc, clock_timestamp()
            FROM accounts WHERE account_id = @account_id;
            """, connection);
        lookup.Parameters.AddWithValue("account_id", accountId);
        await using var current = await lookup.ExecuteReaderAsync(cancellationToken);
        if (!await current.ReadAsync(cancellationToken))
        {
            throw new InvalidOperationException("Account not found.");
        }
        var profile = ReadProfile(current);
        var retryAfter = (profile.NicknameUpdatedAtUtc!.Value
            .AddSeconds(PublicNickname.MinimumUpdateIntervalSeconds) - current.GetFieldValue<DateTimeOffset>(3)).TotalSeconds;
        return new UpdateNicknameOutcome(profile, Math.Max(1, (int)Math.Ceiling(retryAfter)));
    }

    private static async Task<AccountProfile?> FindAsync(
        NpgsqlConnection connection,
        ExternalIdentity identity,
        CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("""
            SELECT a.account_id, a.nickname, a.nickname_updated_at_utc
            FROM external_identities AS e
            JOIN accounts AS a ON a.account_id = e.account_id
            WHERE e.issuer = @issuer AND e.subject = @subject;
            """, connection);
        command.Parameters.AddWithValue("issuer", identity.Issuer);
        command.Parameters.AddWithValue("subject", identity.Subject);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken) ? ReadProfile(reader) : null;
    }

    private static AccountProfile ReadProfile(NpgsqlDataReader reader) => new(
        reader.GetGuid(0),
        reader.GetString(1),
        reader.IsDBNull(2) ? null : reader.GetFieldValue<DateTimeOffset>(2));
}
