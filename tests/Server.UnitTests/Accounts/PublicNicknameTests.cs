using EsportsTraining.Domain.Accounts;
using Xunit;

namespace EsportsTraining.Server.UnitTests.Accounts;

public sealed class PublicNicknameTests
{
    [Theory]
    [InlineData("  玩家  ", "玩家")]
    [InlineData("\u3000你好 😀\u3000", "你好 😀")]
    [InlineData("O'Brien / \"玩家\"", "O'Brien / \"玩家\"")]
    public void Valid_names_are_trimmed_without_removing_allowed_characters(string input, string expected) =>
        Assert.Equal(expected, PublicNickname.Create(input).Value);

    [Fact]
    public void Length_counts_unicode_scalars_including_supplementary_characters()
    {
        var maximum = string.Concat(Enumerable.Repeat("😀", 32));
        Assert.Equal(maximum, PublicNickname.Create(maximum).Value);
        Assert.Throws<ArgumentException>(() => PublicNickname.Create(maximum + "a"));
        Assert.Throws<ArgumentException>(() => PublicNickname.Create(new string('a', 33)));
        Assert.Throws<ArgumentException>(() => PublicNickname.Create(" \u3000 "));
        Assert.Throws<ArgumentNullException>(() => PublicNickname.Create(null));
    }

    [Fact]
    public void All_controls_and_backslashes_are_rejected_even_at_the_edges()
    {
        foreach (var codePoint in Enumerable.Range(0, 32).Concat(Enumerable.Range(127, 33)))
        {
            Assert.Throws<ArgumentException>(() => PublicNickname.Create($"{(char)codePoint}玩家"));
        }
        Assert.Throws<ArgumentException>(() => PublicNickname.Create("玩家\\name"));
        Assert.Throws<ArgumentException>(() => PublicNickname.Create("玩家\n"));
        Assert.Throws<ArgumentException>(() => PublicNickname.Create("\t玩家"));
    }

    [Fact]
    public void Unpaired_surrogates_are_rejected()
    {
        Assert.Throws<ArgumentException>(() => PublicNickname.Create(new string('\ud800', 1)));
        Assert.Throws<ArgumentException>(() => PublicNickname.Create(new string('\udc00', 1)));
    }

    [Fact]
    public void External_identity_keeps_exact_issuer_and_subject_values()
    {
        var identity = new ExternalIdentity("https://issuer.example/", "User");
        Assert.NotEqual(identity, new ExternalIdentity("https://issuer.example", "User"));
        Assert.NotEqual(identity, new ExternalIdentity("https://issuer.example/", "user"));
        Assert.Throws<ArgumentException>(() => new ExternalIdentity(" ", "user"));
        Assert.Throws<ArgumentException>(() => new ExternalIdentity("issuer", ""));
        Assert.Throws<ArgumentException>(() => new ExternalIdentity("issuer", "user\0"));
    }
}
