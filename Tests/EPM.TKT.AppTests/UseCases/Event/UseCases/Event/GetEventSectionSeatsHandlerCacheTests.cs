using EPM.TKT.App.Repositories;
using EPM.TKT.App.UseCases.Event;
using EPM.TKT.Domain.Models.Event;
using Microsoft.Extensions.Caching.Memory;
using Moq;

namespace EPM.TKT.AppTests.UseCases.Event.UseCases.Event;

[TestFixture]
public sealed class GetEventSectionSeatsHandlerTests
{
    private Mock<IEventRepository> _events = null!;
    private MemoryCache _cache = null!;
    private GetEventSectionSeatsHandler _handler = null!;

    [SetUp]
    public void SetUp()
    {
        _events = new Mock<IEventRepository>();
        _cache = new MemoryCache(new MemoryCacheOptions());
        _handler = new GetEventSectionSeatsHandler(_events.Object, _cache);
    }

    [TearDown]
    public void TearDown() => _cache.Dispose();

    private static IReadOnlyList<SeatAvailabilityModel> Seats(long firstSeatId) =>
        [new SeatAvailabilityModel { EventSeatId = firstSeatId }];

    private void SetupSeats(int eventId, int sectionId, IReadOnlyList<SeatAvailabilityModel> seats) =>
        _events.Setup(r => r.GetSeatsAsync(eventId, sectionId, It.IsAny<CancellationToken>()))
               .ReturnsAsync(seats);

    private async Task<IReadOnlyList<SeatAvailabilityModel>> QueryAsync(int eventId, int sectionId)
    {
        var result = await _handler.HandleAsync(
            new GetEventSectionSeatsQuery(eventId, sectionId), CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        return result.Value;
    }

    // ── HandleAsync ───────────────────────────────────────────────────────────

    [Test]
    public async Task HandleAsync_FirstCall_ReturnsRepositoryData()
    {
        var data = Seats(1);
        SetupSeats(1, 10, data);

        var result = await QueryAsync(1, 10);

        Assert.That(result, Is.SameAs(data));
        _events.Verify(r => r.GetSeatsAsync(1, 10, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public async Task HandleAsync_SameKeyTwice_HitsRepositoryOnce()
    {
        var data = Seats(1);
        SetupSeats(1, 10, data);

        var first = await QueryAsync(1, 10);
        var second = await QueryAsync(1, 10);

        Assert.That(second, Is.SameAs(first));
        _events.Verify(r => r.GetSeatsAsync(1, 10, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public async Task HandleAsync_DifferentSections_CachedIndependently()
    {
        var s10 = Seats(1);
        var s20 = Seats(2);
        SetupSeats(1, 10, s10);
        SetupSeats(1, 20, s20);

        var r10 = await QueryAsync(1, 10);
        var r20 = await QueryAsync(1, 20);
        var r10Again = await QueryAsync(1, 10);

        Assert.Multiple(() =>
        {
            Assert.That(r10, Is.SameAs(s10));
            Assert.That(r20, Is.SameAs(s20));
            Assert.That(r10Again, Is.SameAs(s10));
        });
        _events.Verify(r => r.GetSeatsAsync(1, 10, It.IsAny<CancellationToken>()), Times.Once);
        _events.Verify(r => r.GetSeatsAsync(1, 20, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public async Task HandleAsync_DifferentEvents_CachedIndependently()
    {
        var e1 = Seats(1);
        var e2 = Seats(2);
        SetupSeats(1, 10, e1);
        SetupSeats(2, 10, e2);

        var r1 = await QueryAsync(1, 10);
        var r2 = await QueryAsync(2, 10);

        Assert.Multiple(() =>
        {
            Assert.That(r1, Is.SameAs(e1));
            Assert.That(r2, Is.SameAs(e2));
        });
        _events.Verify(r => r.GetSeatsAsync(1, 10, It.IsAny<CancellationToken>()), Times.Once);
        _events.Verify(r => r.GetSeatsAsync(2, 10, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public async Task HandleAsync_EmptySeatList_IsCached()
    {
        SetupSeats(1, 10, []);

        await QueryAsync(1, 10);
        var second = await QueryAsync(1, 10);

        Assert.That(second, Is.Empty);
        _events.Verify(r => r.GetSeatsAsync(1, 10, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public async Task HandleAsync_AfterCacheCleared_HitsRepositoryAgain()
    {
        SetupSeats(1, 10, Seats(1));

        await QueryAsync(1, 10);
        _cache.Clear();
        await QueryAsync(1, 10);

        _events.Verify(r => r.GetSeatsAsync(1, 10, It.IsAny<CancellationToken>()), Times.Exactly(2));
    }
}