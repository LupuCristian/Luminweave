using Luminweave.Web.Models;

namespace Luminweave.Core.Tests;

public sealed class ObservationRequestTests
{
    [Fact]
    public void SixSeedFamiliesProduceSixDistinctOptionalRequests()
    {
        var requests = Enumerable.Range(0, 6)
            .Select(seed => ObservationRequests.For(GameEngine.Start((ulong)seed)))
            .ToArray();

        Assert.Equal(6, requests.Select(request => request.Title).Distinct().Count());
        Assert.All(requests, request =>
        {
            Assert.True(request.Target > 0);
            Assert.InRange(request.ProgressPercent, 0, 100);
            Assert.False(string.IsNullOrWhiteSpace(request.Description));
            Assert.False(string.IsNullOrWhiteSpace(request.MeasureLabel));
        });
    }

    [Fact]
    public void ProgressPresentationClampsValuesBeyondTheOptionalTarget()
    {
        var request = new ObservationRequest(
            "Test request",
            "Test description",
            "forms",
            Current: 12,
            Target: 7);

        Assert.True(request.IsComplete);
        Assert.Equal(100, request.ProgressPercent);
        Assert.Equal("7 / 7", request.ProgressText);
    }
}
