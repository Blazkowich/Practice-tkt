using System.Reflection;
using EPM.TKT.WebApi.Controllers;
using Microsoft.AspNetCore.Mvc;

namespace EPM.TKT.WebAPITests.Controllers;

[TestFixture]
public sealed class EventsControllerCacheAttributeTests
{
    private static ResponseCacheAttribute GetAttribute(string methodName)
    {
        var method = typeof(EventsController).GetMethod(methodName)
                     ?? throw new AssertionException($"Method {methodName} not found.");
        var attribute = method.GetCustomAttribute<ResponseCacheAttribute>();
        Assert.That(attribute, Is.Not.Null, $"{methodName} must have [ResponseCache].");
        return attribute!;
    }

    // ── GetAllAsync ───────────────────────────────────────────────────────────

    [Test]
    public void GetAllAsync_IsCachedForTenMinutes_Publicly()
    {
        var attribute = GetAttribute(nameof(EventsController.GetAllAsync));

        Assert.Multiple(() =>
        {
            Assert.That(attribute.Duration, Is.EqualTo(600));
            Assert.That(attribute.Location, Is.EqualTo(ResponseCacheLocation.Any));
            Assert.That(attribute.NoStore, Is.False);
        });
    }

    // ── GetSeatsAsync ─────────────────────────────────────────────────────────

    [Test]
    public void GetSeatsAsync_IsCachedForFiveMinutes_Publicly()
    {
        var attribute = GetAttribute(nameof(EventsController.GetSeatsAsync));

        Assert.Multiple(() =>
        {
            Assert.That(attribute.Duration, Is.EqualTo(300));
            Assert.That(attribute.Location, Is.EqualTo(ResponseCacheLocation.Any));
            Assert.That(attribute.NoStore, Is.False);
        });
    }
}