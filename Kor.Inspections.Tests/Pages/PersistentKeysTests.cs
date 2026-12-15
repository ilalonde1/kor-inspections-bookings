using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using Kor.Inspections.App.Data;
using Kor.Inspections.App.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Kor.Inspections.Tests.Pages;

/// <summary>
/// A booking form opened before an app restart must still submit after it. Each host here
/// stands for one run of the app. Does not cover the live folder's permissions.
/// </summary>
public class PersistentKeysTests
{
    [Theory]
    [InlineData(true, HttpStatusCode.OK)]
    [InlineData(false, HttpStatusCode.BadRequest)] // control: new keys refuse the old form
    public async Task FormOpenedBeforeRestart_IsAcceptedOnlyWhenKeysAreKept(bool sameFolder, HttpStatusCode expected)
    {
        var root = Directory.CreateTempSubdirectory("kor-keys-");
        try
        {
            var first = root.CreateSubdirectory("first").FullName;
            var second = sameFolder ? first : root.CreateSubdirectory("second").FullName;

            string token, cookie;
            await using (var before = new KeyFolderFactory(first))
            {
                using var client = CreateClient(before);
                var page = await client.GetAsync("/");
                page.EnsureSuccessStatusCode();
                token = Regex.Match(
                    await page.Content.ReadAsStringAsync(),
                    "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value;
                cookie = page.Headers.GetValues("Set-Cookie").Single(c => c.Contains("Antiforgery")).Split(';')[0];
            }

            Assert.NotEmpty(token);
            var keyFile = Assert.Single(Directory.GetFiles(first, "key-*.xml"));
            if (OperatingSystem.IsWindows())
                Assert.Contains("DpapiXmlDecryptor", File.ReadAllText(keyFile));

            await using var after = new KeyFolderFactory(second);
            using var afterClient = CreateClient(after);
            using var request = new HttpRequestMessage(
                HttpMethod.Post, "/?handler=ProjectEmailVerificationStatus");
            request.Headers.Add("RequestVerificationToken", token);
            request.Headers.Add("Cookie", cookie);
            request.Content = new StringContent(
                "{\"projectNumber\":\"\",\"email\":\"\"}", Encoding.UTF8, "application/json");

            var response = await afterClient.SendAsync(request);

            Assert.Equal(expected, response.StatusCode);
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    private static HttpClient CreateClient(KeyFolderFactory factory) =>
        factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("http://localhost"),
            AllowAutoRedirect = false,
            HandleCookies = false
        });

    private sealed class KeyFolderFactory(string keyFolder) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Development");
            builder.UseSetting(PersistentKeys.FolderSetting, keyFolder);
            var databaseName = "keys-" + Guid.NewGuid().ToString("N");
            builder.ConfigureServices(services =>
            {
                services.RemoveAll(typeof(DbContextOptions<InspectionsContext>));
                services.RemoveAll(typeof(InspectionsContext));
                services.AddDbContext<InspectionsContext>(options => options.UseInMemoryDatabase(databaseName));
            });
        }
    }
}
