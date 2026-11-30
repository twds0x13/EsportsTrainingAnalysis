namespace EsportsTraining.Domain.Accounts;

public sealed record ExternalIdentity
{
    public ExternalIdentity(string issuer, string subject)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(issuer);
        ArgumentException.ThrowIfNullOrWhiteSpace(subject);
        if (issuer.Contains('\0') || subject.Contains('\0'))
        {
            throw new ArgumentException("External identity must not contain null characters.");
        }
        Issuer = issuer;
        Subject = subject;
    }

    public string Issuer { get; }
    public string Subject { get; }
}
