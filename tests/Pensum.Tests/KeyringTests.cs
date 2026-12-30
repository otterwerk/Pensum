using OtterKit.App;
namespace Pensum.Tests;

public sealed class KeyringTests
{
    // Only where a keyring answers, which a build server has none of. To run it here: see docs/DEVELOPING.md.
    [Fact]
    public void A_token_goes_into_the_keyring_and_out_again()
    {
        if (Environment.GetEnvironmentVariable("PENSUM_KEYRING") is not "1")
            Assert.Skip("Set PENSUM_KEYRING=1 on a desktop with a keyring");
        var tokens = new TokenStore();
        Assert.True(tokens.Keeps);
        tokens.Write("pensum-test", "s3cret");
        Assert.Equal("s3cret", new TokenStore().Read("pensum-test"));
        tokens.Delete("pensum-test");
        Assert.Null(new TokenStore().Read("pensum-test"));
    }

    [Fact]
    public void A_token_of_Pensum_0_1_moves_to_where_other_apps_find_it()
    {
        if (Environment.GetEnvironmentVariable("PENSUM_KEYRING") is not "1" || OperatingSystem.IsWindows())
            Assert.Skip("Set PENSUM_KEYRING=1 on a Linux desktop with a keyring");
        Assert.True(Keyring.Write("Pensum:pensum-old", "s3cret"));
        var tokens = new TokenStore();
        try
        {
            Assert.Equal("s3cret", tokens.Read("pensum-old"));
            Assert.Null(Keyring.Read("Pensum:pensum-old"));
            Assert.Equal("s3cret", AzureTokens.Read("Pensum", "pensum-old"));
        }
        finally
        {
            tokens.Delete("pensum-old");
        }
    }
}
