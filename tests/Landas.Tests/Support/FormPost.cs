using System.Text.RegularExpressions;

namespace Landas.Tests.Support;

/// <summary>Sends forms the way a browser does: open the page, take its token, post.</summary>
public static partial class FormPost
{
    public static async Task<HttpResponseMessage> PostFormAsync(
        this HttpClient browser, string page, string action, params (string Name, string Value)[] fields)
    {
        var token = await browser.GetTokenAsync(page);
        var form = fields.Append(("__RequestVerificationToken", token))
            .Select(f => new KeyValuePair<string, string>(f.Item1, f.Item2));
        return await browser.PostAsync(action, new FormUrlEncodedContent(form));
    }

    public static async Task<string> GetTokenAsync(this HttpClient browser, string page)
    {
        var html = await browser.GetStringAsync(page);
        var match = TokenField().Match(html);
        Assert.That(match.Success, Is.True, $"{page} has no form token");
        return match.Groups[1].Value;
    }

    [GeneratedRegex("name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"")]
    private static partial Regex TokenField();
}
