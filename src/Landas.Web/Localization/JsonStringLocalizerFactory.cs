using Microsoft.Extensions.Localization;

namespace Landas.Web.Localization;

/// <summary>Lets ASP.NET Core and Data Annotations use the same JSON texts as the pages.</summary>
public class JsonStringLocalizerFactory(IStringLocalizer localizer) : IStringLocalizerFactory
{
    public IStringLocalizer Create(Type resourceSource) => localizer;

    public IStringLocalizer Create(string baseName, string location) => localizer;
}
