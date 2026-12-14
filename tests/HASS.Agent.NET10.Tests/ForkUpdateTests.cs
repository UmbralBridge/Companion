using System.Net;
using System.Security.Cryptography;
using HASS.Agent.Companion.PrivateAccess;
using HASS.Agent.Companion.Runtime;

namespace HASS.Agent.Companion.Tests;

public class ForkUpdateTests
{
    private const string Api = "https://api.github.com/repos/genio720/HASS.Agent.NET10/releases";
    private const string Page = "https://github.com/genio720/HASS.Agent.NET10/releases";

    private sealed class GitHub(params string[] replies) : HttpMessageHandler
    {
        public List<string> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            var reply = replies[Requests.Count];
            Requests.Add(request.RequestUri!.AbsoluteUri);
            return Task.FromResult(new HttpResponseMessage(reply == "404" ? HttpStatusCode.NotFound : HttpStatusCode.OK)
            {
                Content = new StringContent(reply)
            });
        }
    }

    [Fact]
    public async Task EmptyForkDoesNotFallBackToUpstream()
    {
        using var github = new GitHub("404", "[]");
        using var client = new HttpClient(github);
        var result = await AppUpdateService.CheckReleaseAsync(client, "10.14.1", false, TestContext.Current.CancellationToken);
        Assert.Equal([Api + "/latest", Api + "?per_page=1"], github.Requests);
        Assert.Null(result.Error);
        Assert.False(result.UpdateAvailable);
        Assert.Equal(Page, result.ReleaseUrl);
    }

    [Fact]
    public async Task StableReleaseOnlyOffersMatchingForkAsset()
    {
        using var github = new GitHub("""
            {"tag_name":"v10.15.0","html_url":"https://example.com","assets":[
              {"name":"HASS.Agent.NET10.msi","browser_download_url":"https://github.com/v1k70rk4/HASS.Agent.NET10/releases/download/v10.15.0/HASS.Agent.NET10.msi"},
              {"name":"HASS.Agent.NET10-Setup-10.15.0.exe","browser_download_url":"https://github.com/genio720/HASS.Agent.NET10/releases/download/v10.15.0/HASS.Agent.NET10-Setup-10.15.0.exe"}
            ]}
            """);
        using var client = new HttpClient(github);
        var result = await AppUpdateService.CheckReleaseAsync(client, "10.14.1", false, TestContext.Current.CancellationToken);
        Assert.Equal(Api + "/latest", Assert.Single(github.Requests));
        Assert.True(result.UpdateAvailable);
        Assert.Equal(Page + "/tag/v10.15.0", result.ReleaseUrl);
        Assert.Equal(Page + "/download/v10.15.0/HASS.Agent.NET10-Setup-10.15.0.exe", result.DownloadUrl);
        Assert.Equal("Private.NoInstaller", PrivateUpdate.BlockReason(result with { DownloadUrl = "https://example.org/setup.exe" }));
        Assert.Equal("Private.NoInstaller", PrivateUpdate.BlockReason(result with { InstalledVersion = "10.15.0" }));
        Assert.Equal("Private.NoInstaller", PrivateUpdate.BlockReason(result with { AssetName = null }));
        Assert.Equal("Private.NoInstaller", PrivateUpdate.BlockReason(result with { LatestVersion = "v10.15.0-beta.1" }));
        Assert.Equal(MLDsaAlgorithm.MLDsa87.PublicKeySizeInBytes,
            Convert.FromBase64String(AppUpdateService.ReadSigningKey()).Length);
        if (MLDsa.IsSupported)
            Assert.Null(PrivateUpdate.BlockReason(result));
        else
            Assert.Equal("Private.Unsupported", PrivateUpdate.BlockReason(result));
    }

    [Theory]
    [InlineData("10.15.0-beta.1", true)]
    [InlineData("10.15.0-beta.2", false)]
    [InlineData("10.15.0", false)]
    public async Task BetaChannelFindsTheLatestEligibleInstaller(string installed, bool newer)
    {
        using var github = new GitHub("""
            [{"tag_name":"v12.0.0-alpha.1","prerelease":true},
             {"tag_name":"v11.0.0-rc.1","prerelease":true},
             {"tag_name":"v10.15.0-beta.1","prerelease":true},
             {"tag_name":"v10.15.0-beta.2","prerelease":true,"assets":[
               {"name":"HASS.Agent.NET10-Setup-10.15.0-beta.2.exe",
                "browser_download_url":"https://github.com/genio720/HASS.Agent.NET10/releases/download/v10.15.0-beta.2/HASS.Agent.NET10-Setup-10.15.0-beta.2.exe"}]},
             {"tag_name":"v10.14.0"}]
            """);
        using var client = new HttpClient(github);
        var update = await AppUpdateService.CheckReleaseAsync(client, installed, true, TestContext.Current.CancellationToken);
        Assert.Equal("v10.15.0-beta.2", update.LatestVersion);
        Assert.Equal(newer, update.UpdateAvailable);
        Assert.Equal("Private.NoInstaller", PrivateUpdate.BlockReason(update));
        Assert.Equal(newer ? (MLDsa.IsSupported ? null : "Private.Unsupported") : "Private.NoInstaller",
            PrivateUpdate.BlockReason(update, true));
    }

    [Fact]
    public async Task StableReleaseWinsOverBetasOfTheSameVersion()
    {
        using var github = new GitHub("""[{"tag_name":"v10.15.0-beta.10","prerelease":true},{"tag_name":"v10.15.0"}]""");
        using var client = new HttpClient(github);
        var update = await AppUpdateService.CheckReleaseAsync(client, "10.15.0-beta.2", true, TestContext.Current.CancellationToken);
        Assert.Equal("v10.15.0", update.LatestVersion);
        Assert.True(update.UpdateAvailable);
    }

    [Fact]
    public async Task BetaChannelSkipsDrafts()
    {
        using var github = new GitHub("""[{"draft":true,"tag_name":"v11.0.0"},{"tag_name":"v10.15.0-beta.1","prerelease":true}]""");
        using var client = new HttpClient(github);
        var result = await AppUpdateService.CheckReleaseAsync(client, "10.14.1", true, TestContext.Current.CancellationToken);
        Assert.Equal(Api + "?per_page=100", Assert.Single(github.Requests));
        Assert.True(result.UpdateAvailable);
        Assert.Equal(Page + "/tag/v10.15.0-beta.1", result.ReleaseUrl);
    }
}
