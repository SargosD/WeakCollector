using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;
using WeakCollector.Data;
using WeakCollector.GraphQL.Api.Models;
using WeakCollector.GraphQL.Api.Services;
using WeakCollector.GraphQL.Api.Tests.Support;

namespace WeakCollector.GraphQL.Api.Tests.Services;

public sealed class MeterReadingServiceTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>, IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 11, 20, 12, 0, 0, TimeSpan.Zero);

    private readonly MeterReadingService _service = new(postgres, new FakeTimeProvider(Now));

    public void Dispose() => _service.Dispose();

    [Fact]
    public async Task GetLatest_ReturnsReadingsFromTheNewestPollOnly()
    {
        var newestEnergy = Reading("Bedroom", "energy", Now);
        var newestAir = Reading("Garage", "air_quality", Now);
        await SeedAsync(
            Reading("Kitchen", "energy", Now.AddMinutes(-3)),
            Reading("Hall", "motion", Now.AddMinutes(-1)),
            newestEnergy,
            newestAir);

        var readings = await _service.GetLatest().ToListAsync(TestContext.Current.CancellationToken);

        readings.Select(r => r.Id).ShouldBe([newestEnergy.Id, newestAir.Id]);
    }

    [Fact]
    public async Task GetLatest_ReturnsTheLocationName()
    {
        await SeedAsync(Reading("Kitchen", "energy", Now));

        var readings = await _service.GetLatest().ToListAsync(TestContext.Current.CancellationToken);

        readings.ShouldHaveSingleItem().Location.ShouldBe("Kitchen");
    }

    [Fact]
    public async Task GetLatest_NoReadings_ReturnsNothing()
    {
        await SeedAsync();

        var readings = await _service.GetLatest().ToListAsync(TestContext.Current.CancellationToken);

        readings.ShouldBeEmpty();
    }

    [Fact]
    public async Task GetAll_ReturnsReadingsFromEveryPoll()
    {
        var first = Reading("Kitchen", "energy", Now.AddMinutes(-1));
        var second = Reading("Garage", "air_quality", Now);
        await SeedAsync(first, second);

        var readings = await _service.GetAll().ToListAsync(TestContext.Current.CancellationToken);

        readings.Select(r => r.Id).ShouldBe([first.Id, second.Id], ignoreOrder: true);
    }

    [Fact]
    public async Task GetMeasurementTrendAsync_ReturnsPointsInsideTheRangeOnly()
    {
        await SeedAsync(
            Reading("Kitchen", "air_quality", Now.AddMinutes(-61), Measure("co2", "500")),
            Reading("Kitchen", "air_quality", Now.AddMinutes(-59), Measure("co2", "510")),
            Reading("Kitchen", "air_quality", Now.AddMinutes(-1), Measure("co2", "520")));

        var points = await _service.GetMeasurementTrendAsync(
            "air_quality", "co2", TimeRange.LastHour, AggregateFunction.Avg, TestContext.Current.CancellationToken);

        points.Select(p => p.Value).ShouldBe([510, 520]);
    }

    [Fact]
    public async Task GetMeasurementTrendAsync_ParsesNumbers()
    {
        await SeedAsync(
            Reading("Bedroom", "energy", Now.AddMinutes(-2), Measure("energy", "819.12")),
            Reading("Bedroom", "energy", Now.AddMinutes(-1), Measure("energy", "1.5E+3")));

        var points = await _service.GetMeasurementTrendAsync(
            "energy", "energy", TimeRange.LastHour, AggregateFunction.Avg, TestContext.Current.CancellationToken);

        points.ShouldBe(
        [
            new TrendPoint("Bedroom", Now.AddMinutes(-2), 819.12),
            new TrendPoint("Bedroom", Now.AddMinutes(-1), 1500),
        ]);
    }

    [Fact]
    public async Task GetMeasurementTrendAsync_ReturnsBooleansAsOneAndZero()
    {
        await SeedAsync(
            Reading("Hall", "motion", Now.AddMinutes(-2), Measure("motionDetected", "true", MeasurementValueType.Boolean)),
            Reading("Hall", "motion", Now.AddMinutes(-1), Measure("motionDetected", "false", MeasurementValueType.Boolean)));

        var points = await _service.GetMeasurementTrendAsync(
            "motion", "motionDetected", TimeRange.LastHour, AggregateFunction.Avg, TestContext.Current.CancellationToken);

        points.Select(p => p.Value).ShouldBe([1, 0]);
    }

    [Fact]
    public async Task GetMeasurementTrendAsync_AveragesEachBucketPerLocationAtTheBucketStart()
    {
        await SeedAsync(
            Reading("Kitchen", "air_quality", Now.AddMinutes(-14), Measure("co2", "500")),
            Reading("Kitchen", "air_quality", Now.AddMinutes(-13), Measure("co2", "520")),
            Reading("Garage", "air_quality", Now.AddMinutes(-13), Measure("co2", "300")));

        var points = await _service.GetMeasurementTrendAsync(
            "air_quality", "co2", TimeRange.LastDay, AggregateFunction.Avg, TestContext.Current.CancellationToken);

        points.ShouldBe(
        [
            new TrendPoint("Garage", Now.AddMinutes(-15), 300),
            new TrendPoint("Kitchen", Now.AddMinutes(-15), 510),
        ]);
    }

    [Theory]
    [InlineData(AggregateFunction.Min, 500)]
    [InlineData(AggregateFunction.Max, 520)]
    public async Task GetMeasurementTrendAsync_AppliesTheRequestedFunctionToEachBucket(
        AggregateFunction aggregate,
        double expected)
    {
        await SeedAsync(
            Reading("Kitchen", "air_quality", Now.AddMinutes(-14), Measure("co2", "500")),
            Reading("Kitchen", "air_quality", Now.AddMinutes(-13), Measure("co2", "520")));

        var points = await _service.GetMeasurementTrendAsync(
            "air_quality", "co2", TimeRange.LastDay, aggregate, TestContext.Current.CancellationToken);

        points.ShouldHaveSingleItem().Value.ShouldBe(expected);
    }

    [Fact]
    public async Task GetMeasurementTrendAsync_ReturnsTheShareOfTrueForBooleanBuckets()
    {
        await SeedAsync(
            Reading("Hall", "motion", Now.AddMinutes(-14), Measure("motionDetected", "true", MeasurementValueType.Boolean)),
            Reading("Hall", "motion", Now.AddMinutes(-13), Measure("motionDetected", "false", MeasurementValueType.Boolean)));

        var points = await _service.GetMeasurementTrendAsync(
            "motion", "motionDetected", TimeRange.LastDay, AggregateFunction.Avg, TestContext.Current.CancellationToken);

        points.ShouldHaveSingleItem().Value.ShouldBe(0.5);
    }

    [Fact]
    public async Task GetMeasurementTrendAsync_ReturnsOnlyTheRequestedMetric()
    {
        await SeedAsync(
            Reading("Garage", "air_quality", Now.AddMinutes(-1), Measure("co2", "330"), Measure("pm25", "22")),
            Reading("Garage", "co2_meter", Now.AddMinutes(-1), Measure("co2", "999")));

        var points = await _service.GetMeasurementTrendAsync(
            "air_quality", "co2", TimeRange.LastHour, AggregateFunction.Avg, TestContext.Current.CancellationToken);

        points.ShouldHaveSingleItem().Value.ShouldBe(330);
    }

    [Fact]
    public async Task GetMeasurementTrendAsync_TextMeasurement_ReturnsNothing()
    {
        await SeedAsync(Reading("Kitchen", "water_leak", Now.AddMinutes(-1), Measure("zone", "basement", MeasurementValueType.Text)));

        var points = await _service.GetMeasurementTrendAsync(
            "water_leak", "zone", TimeRange.LastHour, AggregateFunction.Avg, TestContext.Current.CancellationToken);

        points.ShouldBeEmpty();
    }

    [Fact]
    public async Task GetMeasurementTrendAsync_OrdersByBucketThenLocation()
    {
        await SeedAsync(
            Reading("Kitchen", "air_quality", Now.AddMinutes(-1), Measure("co2", "590")),
            Reading("Garage", "air_quality", Now.AddMinutes(-1), Measure("co2", "330")),
            Reading("Kitchen", "air_quality", Now.AddMinutes(-2), Measure("co2", "580")));

        var points = await _service.GetMeasurementTrendAsync(
            "air_quality", "co2", TimeRange.LastHour, AggregateFunction.Avg, TestContext.Current.CancellationToken);

        points.Select(p => (p.Location, p.Value)).ShouldBe([("Kitchen", 580), ("Garage", 330), ("Kitchen", 590)]);
    }

    [Fact]
    public async Task GetMetricsAsync_ReturnsEachNumberAndBooleanMetricOnceOrderedByTypeAndName()
    {
        await SeedAsync(
            Reading("Hall", "motion", Now.AddMinutes(-1), Measure("motionDetected", "true", MeasurementValueType.Boolean)),
            Reading("Kitchen", "air_quality", Now.AddMinutes(-1), Measure("pm25", "8"), Measure("co2", "590")),
            Reading("Garage", "air_quality", Now.AddMinutes(-1), Measure("co2", "330")),
            Reading("Garage", "water_leak", Now.AddMinutes(-1), Measure("zone", "basement", MeasurementValueType.Text)));

        var metrics = await _service.GetMetricsAsync(TimeRange.LastHour, TestContext.Current.CancellationToken);

        metrics.ShouldBe(
        [
            new MetricInfo("air_quality", "co2", MeasurementValueType.Number),
            new MetricInfo("air_quality", "pm25", MeasurementValueType.Number),
            new MetricInfo("motion", "motionDetected", MeasurementValueType.Boolean),
        ]);
    }

    [Fact]
    public async Task GetMetricsAsync_LeavesOutMetricsWithoutDataInTheRange()
    {
        await SeedAsync(
            Reading("Bedroom", "energy", Now.AddMinutes(-61), Measure("energy", "4.21")),
            Reading("Kitchen", "air_quality", Now.AddMinutes(-1), Measure("co2", "590")));

        var metrics = await _service.GetMetricsAsync(TimeRange.LastHour, TestContext.Current.CancellationToken);

        metrics.ShouldHaveSingleItem().Name.ShouldBe("co2");
    }

    [Theory]
    [InlineData(AggregateFunction.Avg, 510)]
    [InlineData(AggregateFunction.Min, 500)]
    [InlineData(AggregateFunction.Max, 520)]
    public async Task GetAggregationAsync_AppliesTheRequestedFunctionPerLocation(
        AggregateFunction aggregate,
        double expectedKitchen)
    {
        await SeedAsync(
            Reading("Kitchen", "air_quality", Now.AddMinutes(-2), Measure("co2", "500")),
            Reading("Kitchen", "air_quality", Now.AddMinutes(-1), Measure("co2", "520")),
            Reading("Garage", "air_quality", Now.AddMinutes(-1), Measure("co2", "300")));

        var aggregation = await _service.GetAggregationAsync(
            "air_quality", "co2", TimeRange.LastHour, aggregate, TestContext.Current.CancellationToken);

        aggregation.ShouldBe([new Aggregation("Garage", 300), new Aggregation("Kitchen", expectedKitchen)]);
    }

    [Fact]
    public async Task GetAggregationAsync_LeavesOutReadingsOutsideTheRange()
    {
        await SeedAsync(
            Reading("Kitchen", "air_quality", Now.AddMinutes(-61), Measure("co2", "900")),
            Reading("Kitchen", "air_quality", Now.AddMinutes(-1), Measure("co2", "500")));

        var aggregation = await _service.GetAggregationAsync(
            "air_quality", "co2", TimeRange.LastHour, AggregateFunction.Max, TestContext.Current.CancellationToken);

        aggregation.ShouldHaveSingleItem().Value.ShouldBe(500);
    }

    [Fact]
    public async Task GetAggregationAsync_ReturnsTheShareOfTrueForBooleans()
    {
        await SeedAsync(
            Reading("Hall", "motion", Now.AddMinutes(-4), Measure("motionDetected", "true", MeasurementValueType.Boolean)),
            Reading("Hall", "motion", Now.AddMinutes(-3), Measure("motionDetected", "false", MeasurementValueType.Boolean)),
            Reading("Hall", "motion", Now.AddMinutes(-2), Measure("motionDetected", "true", MeasurementValueType.Boolean)),
            Reading("Hall", "motion", Now.AddMinutes(-1), Measure("motionDetected", "true", MeasurementValueType.Boolean)));

        var aggregation = await _service.GetAggregationAsync(
            "motion", "motionDetected", TimeRange.LastHour, AggregateFunction.Avg, TestContext.Current.CancellationToken);

        aggregation.ShouldHaveSingleItem().Value.ShouldBe(0.75);
    }

    private static Measurement Measure(
        string name,
        string value,
        MeasurementValueType type = MeasurementValueType.Number) =>
        new() { Name = name, Value = value, ValueType = type };

    private static MeterReading Reading(
        string location,
        string type,
        DateTimeOffset polledAt,
        params Measurement[] measurements) =>
        new()
        {
            PollId = Guid.NewGuid(),
            PolledAt = polledAt,
            Type = type,
            Location = location,
            Measurements = [.. measurements],
        };

    private async Task SeedAsync(params MeterReading[] readings)
    {
        await using var db = postgres.CreateDbContext();
        await db.MeterReadings.ExecuteDeleteAsync(TestContext.Current.CancellationToken);
        db.MeterReadings.AddRange(readings);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
    }
}
