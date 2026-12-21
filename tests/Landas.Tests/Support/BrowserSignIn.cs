using System.Net;
using System.Net.Http.Json;

namespace Landas.Tests.Support;

/// <summary>Signs a test browser in, and sends JSON the way the map screens do.</summary>
public static class BrowserSignIn
{
    public static async Task<HttpClient> SignInAsync(this LandasApp app, string userName, string password)
    {
        var browser = app.CreateBrowser();
        using var response = await browser.PostFormAsync("/account/login", "/account/login",
            ("UserName", userName), ("Password", password), ("RememberMe", "false"));
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        return browser;
    }

    /// <summary>Sends JSON with the antiforgery header.</summary>
    public static async Task<HttpResponseMessage> SendJsonAsync(this HttpClient browser, HttpMethod method, string path, object body, string tokenFrom = "/you")
    {
        using var request = new HttpRequestMessage(method, path) { Content = JsonContent.Create(body) };
        request.Headers.Add("RequestVerificationToken", await browser.GetTokenAsync(tokenFrom));
        return await browser.SendAsync(request);
    }
}
