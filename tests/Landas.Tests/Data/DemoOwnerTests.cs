using Landas.Tests.Support;
using Landas.Web.Data.Seed;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace Landas.Tests.Data;

public class DemoOwnerTests : DatabaseTest
{
    [Test]
    public async Task Demo_rows_get_an_owner_when_the_password_is_set_later()
    {
        // Arrange: the first start has no demo password, so no accounts.
        await Get<DemoSeeder>().SeedAsync();
        var configuration = Get<IConfiguration>();
        configuration["Demo:Password"] = "a long demo sentence 47";

        // Act
        await Get<DemoSeeder>().SeedAsync();

        // Assert
        Assert.Multiple(async () =>
        {
            Assert.That(await Db.Mapathons.Where(m => m.IsDemo).Select(m => m.Organizer!.UserName).SingleAsync(), Is.EqualTo("demo_organizer"));
            Assert.That(await Db.Reports.Where(r => r.IsDemo).Select(r => r.Reporter!.UserName).Distinct().ToListAsync(), Is.EqualTo(new[] { "demo_walker" }));
        });
    }
}
