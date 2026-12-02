using EPM.TKT.App.Repositories;
using EPM.TKT.App.UseCases.Event;
using EPM.TKT.Domain.Models.Event;
using Microsoft.Extensions.Caching.Memory;
using Moq;

namespace EPM.TKT.AppTests.UseCases.Event;

[TestFixture]
public sealed class GetEventsHandlerTests
{
    private Mock<IEventRepository> _events = null!;
    private MemoryCache _cache = null!;
    private GetEventsHandler _handler = null!;

    [SetUp]
    public void SetUp()
    {
        _events = new Mock<IEventRepository>();
        _cache = new MemoryCache(new MemoryCacheOptions());
        _handler = new GetEventsHandler(_events.Object, _cache);
    }

    [TearDown]
    public void TearDown() => _cache.Dispose();

    private static IReadOnlyList<EventModel> Events(params int[] ids) =>
        [.. ids.Select(id => new EventModel { EventId = id, Name = $"Event {id}" })];

    // ── HandleAsync ───────────────────────────────────────────────────────────

    [Test]
    public async Task HandleAsync_FirstCall_ReturnsRepositoryData()
    {
        var data = Events(1, 2);
        _events.Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>())).ReturnsAsync(data);

        var result = await _handler.HandleAsync(new GetEventsQuery(), CancellationToken.None);

        Assert.That(result, Is.SameAs(data));
        _events.Verify(r => r.GetAllAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public async Task HandleAsync_SecondCall_ReturnsCachedAndSkipsRepository()
    {
        var data = Events(1);
        _events.Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>())).ReturnsAsync(data);

        var first = await _handler.HandleAsync(new GetEventsQuery(), CancellationToken.None);
        var second = await _handler.HandleAsync(new GetEventsQuery(), CancellationToken.None);

        Assert.That(second, Is.SameAs(first));
        _events.Verify(r => r.GetAllAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public async Task HandleAsync_EmptyResult_IsCached()
    {
        _events.Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>())).ReturnsAsync(Events());

        await _handler.HandleAsync(new GetEventsQuery(), CancellationToken.None);
        var second = await _handler.HandleAsync(new GetEventsQuery(), CancellationToken.None);

        Assert.That(second, Is.Empty);
        _events.Verify(r => r.GetAllAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public async Task HandleAsync_AfterCacheCleared_HitsRepositoryAgain()
    {
        var first = Events(1);
        var second = Events(2);
        _events.SetupSequence(r => r.GetAllAsync(It.IsAny<CancellationToken>()))
               .ReturnsAsync(first)
               .ReturnsAsync(second);

        await _handler.HandleAsync(new GetEventsQuery(), CancellationToken.None);
        _cache.Clear();
        var result = await _handler.HandleAsync(new GetEventsQuery(), CancellationToken.None);

        Assert.That(result, Is.SameAs(second));
        _events.Verify(r => r.GetAllAsync(It.IsAny<CancellationToken>()), Times.Exactly(2));
    }
}