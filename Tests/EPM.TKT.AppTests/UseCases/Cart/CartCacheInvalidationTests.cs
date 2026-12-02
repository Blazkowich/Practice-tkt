using EPM.TKT.App.Repositories;
using EPM.TKT.App.UseCases.Cart;
using EPM.TKT.App.UseCases.Event;
using EPM.TKT.Domain.Common;
using EPM.TKT.Domain.Models.Cart;
using EPM.TKT.Domain.Models.Event;
using Microsoft.Extensions.Caching.Memory;
using Moq;

namespace EPM.TKT.AppTests.UseCases.Cart;

[TestFixture]
public sealed class CartCacheInvalidationTests
{
    private const int EventId = 1;
    private const int OtherEventId = 2;
    private const int SectionId = 10;

    private Mock<ICartRepository> _carts = null!;
    private Mock<IEventRepository> _events = null!;
    private MemoryCache _cache = null!;
    private GetEventSectionSeatsHandler _seatsHandler = null!;
    private AddToCartHandler _addHandler = null!;
    private BookCartHandler _bookHandler = null!;

    [SetUp]
    public void SetUp()
    {
        _carts = new Mock<ICartRepository>();
        _events = new Mock<IEventRepository>();
        _cache = new MemoryCache(new MemoryCacheOptions());

        _events.Setup(r => r.GetSeatsAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
               .ReturnsAsync(() => []);

        _seatsHandler = new GetEventSectionSeatsHandler(_events.Object, _cache);
        _addHandler = new AddToCartHandler(_carts.Object, _cache);
        _bookHandler = new BookCartHandler(_carts.Object, _cache);
    }

    [TearDown]
    public void TearDown() => _cache.Dispose();

    private Task<Result<IReadOnlyList<SeatAvailabilityModel>>> QuerySeatsAsync(int eventId) =>
        _seatsHandler.HandleAsync(new GetEventSectionSeatsQuery(eventId, SectionId), CancellationToken.None);

    private void VerifySeatsLoaded(int eventId, int times) =>
        _events.Verify(
            r => r.GetSeatsAsync(eventId, SectionId, It.IsAny<CancellationToken>()),
            Times.Exactly(times));

    private static CartModel Cart(int eventId, int itemCount = 1) => new()
    {
        CartId = Guid.NewGuid(),
        EventId = eventId,
        Items = [.. Enumerable.Range(1, itemCount).Select(i => new CartItemModel { EventSeatId = i, VenueSeatId = i, PriceId = 1 })],
        TotalAmount = itemCount * 10m
    };

    private static AddToCartCommand AddCommand(int eventId) =>
        new(Guid.NewGuid(), Guid.NewGuid(), eventId, VenueSeatId: 100, PriceId: 1);

    private void SetupAddSeat(CartModel cart) =>
        _carts.Setup(r => r.AddSeatAsync(
                   It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<int>(),
                   It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
              .ReturnsAsync(cart);

    // ── AddToCartHandler ──────────────────────────────────────────────────────

    [Test]
    public async Task AddToCart_ReturnsCartFromRepository()
    {
        var cart = Cart(EventId);
        SetupAddSeat(cart);

        var result = await _addHandler.HandleAsync(AddCommand(EventId), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value, Is.SameAs(cart));
        });
    }

    [Test]
    public async Task AddToCart_InvalidatesSeatCache_ForSameEvent()
    {
        SetupAddSeat(Cart(EventId));

        await QuerySeatsAsync(EventId);
        await _addHandler.HandleAsync(AddCommand(EventId), CancellationToken.None);
        await QuerySeatsAsync(EventId);

        VerifySeatsLoaded(EventId, times: 2);
    }

    [Test]
    public async Task AddToCart_DoesNotInvalidateSeatCache_ForOtherEvent()
    {
        SetupAddSeat(Cart(EventId));

        await QuerySeatsAsync(OtherEventId);
        await _addHandler.HandleAsync(AddCommand(EventId), CancellationToken.None);
        await QuerySeatsAsync(OtherEventId);

        VerifySeatsLoaded(OtherEventId, times: 1);
    }

    [Test]
    public async Task AddToCart_CalledTwice_InvalidatesEachTime()
    {
        SetupAddSeat(Cart(EventId));

        await QuerySeatsAsync(EventId);
        await _addHandler.HandleAsync(AddCommand(EventId), CancellationToken.None);
        await QuerySeatsAsync(EventId);
        await _addHandler.HandleAsync(AddCommand(EventId), CancellationToken.None);
        await QuerySeatsAsync(EventId);

        VerifySeatsLoaded(EventId, times: 3);
    }

    [Test]
    public async Task AddToCart_RepositoryThrows_KeepsSeatCache()
    {
        _carts.Setup(r => r.AddSeatAsync(
                   It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<int>(),
                   It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
              .ThrowsAsync(new InvalidOperationException());

        await QuerySeatsAsync(EventId);
        Assert.ThrowsAsync<InvalidOperationException>(
            () => _addHandler.HandleAsync(AddCommand(EventId), CancellationToken.None));
        await QuerySeatsAsync(EventId);

        VerifySeatsLoaded(EventId, times: 1);
    }

    // ── BookCartHandler ───────────────────────────────────────────────────────

    [Test]
    public async Task BookCart_Success_ReturnsPaymentId()
    {
        var cartId = Guid.NewGuid();
        var paymentId = Guid.NewGuid();
        _carts.Setup(r => r.GetAsync(cartId, It.IsAny<CancellationToken>())).ReturnsAsync(Cart(EventId, 2));
        _carts.Setup(r => r.BookAsync(cartId, It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync(paymentId);

        var result = await _bookHandler.HandleAsync(new BookCartCommand(cartId, Guid.NewGuid()), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value, Is.EqualTo(paymentId));
        });
    }

    [Test]
    public async Task BookCart_Success_InvalidatesSeatCache_ForCartEvent()
    {
        var cartId = Guid.NewGuid();
        _carts.Setup(r => r.GetAsync(cartId, It.IsAny<CancellationToken>())).ReturnsAsync(Cart(EventId, 2));
        _carts.Setup(r => r.BookAsync(cartId, It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync(Guid.NewGuid());

        await QuerySeatsAsync(EventId);
        await _bookHandler.HandleAsync(new BookCartCommand(cartId, Guid.NewGuid()), CancellationToken.None);
        await QuerySeatsAsync(EventId);

        VerifySeatsLoaded(EventId, times: 2);
    }

    [Test]
    public async Task BookCart_Success_DoesNotInvalidateSeatCache_ForOtherEvent()
    {
        var cartId = Guid.NewGuid();
        _carts.Setup(r => r.GetAsync(cartId, It.IsAny<CancellationToken>())).ReturnsAsync(Cart(EventId, 2));
        _carts.Setup(r => r.BookAsync(cartId, It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync(Guid.NewGuid());

        await QuerySeatsAsync(OtherEventId);
        await _bookHandler.HandleAsync(new BookCartCommand(cartId, Guid.NewGuid()), CancellationToken.None);
        await QuerySeatsAsync(OtherEventId);

        VerifySeatsLoaded(OtherEventId, times: 1);
    }

    [Test]
    public async Task BookCart_CartNotFound_FailsWithNotFound_AndKeepsCache()
    {
        var cartId = Guid.NewGuid();
        _carts.Setup(r => r.GetAsync(cartId, It.IsAny<CancellationToken>())).ReturnsAsync((CartModel?)null);

        await QuerySeatsAsync(EventId);
        var result = await _bookHandler.HandleAsync(new BookCartCommand(cartId, Guid.NewGuid()), CancellationToken.None);
        await QuerySeatsAsync(EventId);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Type, Is.EqualTo(ErrorType.NotFound));
        });
        _carts.Verify(r => r.BookAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
        VerifySeatsLoaded(EventId, times: 1);
    }

    [Test]
    public async Task BookCart_EmptyCart_FailsWithBadRequest_AndKeepsCache()
    {
        var cartId = Guid.NewGuid();
        _carts.Setup(r => r.GetAsync(cartId, It.IsAny<CancellationToken>())).ReturnsAsync(Cart(EventId, 0));

        await QuerySeatsAsync(EventId);
        var result = await _bookHandler.HandleAsync(new BookCartCommand(cartId, Guid.NewGuid()), CancellationToken.None);
        await QuerySeatsAsync(EventId);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Type, Is.EqualTo(ErrorType.BadRequest));
        });
        _carts.Verify(r => r.BookAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
        VerifySeatsLoaded(EventId, times: 1);
    }

    [Test]
    public async Task BookCart_RepositoryThrows_KeepsSeatCache()
    {
        var cartId = Guid.NewGuid();
        _carts.Setup(r => r.GetAsync(cartId, It.IsAny<CancellationToken>())).ReturnsAsync(Cart(EventId, 1));
        _carts.Setup(r => r.BookAsync(cartId, It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
              .ThrowsAsync(new InvalidOperationException());

        await QuerySeatsAsync(EventId);
        Assert.ThrowsAsync<InvalidOperationException>(
            () => _bookHandler.HandleAsync(new BookCartCommand(cartId, Guid.NewGuid()), CancellationToken.None));
        await QuerySeatsAsync(EventId);

        VerifySeatsLoaded(EventId, times: 1);
    }
}