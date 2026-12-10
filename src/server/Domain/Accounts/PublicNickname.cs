using System.Buffers;
using System.Text;

namespace EsportsTraining.Domain.Accounts;

public sealed record PublicNickname
{
    public const string DefaultValue = "玩家";
    public const int MaximumLength = 32;
    public const int MinimumUpdateIntervalSeconds = 30;

    private PublicNickname(string value) => Value = value;

    public string Value { get; }

    public static PublicNickname Create(string? input)
    {
        ArgumentNullException.ThrowIfNull(input);
        var remaining = input.AsSpan();
        while (!remaining.IsEmpty)
        {
            if (Rune.DecodeFromUtf16(remaining, out var rune, out var consumed) != OperationStatus.Done)
            {
                throw new ArgumentException("Nickname must contain valid Unicode characters.", nameof(input));
            }
            if (Rune.IsControl(rune) || rune.Value == '\\')
            {
                throw new ArgumentException("Nickname must not contain control characters or backslashes.", nameof(input));
            }
            remaining = remaining[consumed..];
        }

        var value = input.Trim();
        var length = value.EnumerateRunes().Count();
        if (length is < 1 or > MaximumLength)
        {
            throw new ArgumentException("Nickname must contain between 1 and 32 Unicode characters after trimming.", nameof(input));
        }
        return new PublicNickname(value);
    }
}
