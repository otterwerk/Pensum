namespace Pensum.Tests;

public sealed class KeyringTests
{
    // Only where a keyring answers, which a build server has none of. To run it here: see docs/DEVELOPING.md.
    [Fact]
    public void A_token_goes_into_the_keyring_and_out_again()
    {
        if (Environment.GetEnvironmentVariable("PENSUM_KEYRING") is not "1" || OperatingSystem.IsWindows())
            Assert.Skip("Set PENSUM_KEYRING=1 on a desktop with a keyring");
        var tokens = new TokenStore();
        Assert.True(tokens.Keeps);
        tokens.Write("pensum-test", "s3cret");
        Assert.Equal("s3cret", new TokenStore().Read("pensum-test"));
        tokens.Delete("pensum-test");
        Assert.Null(new TokenStore().Read("pensum-test"));
    }
}
