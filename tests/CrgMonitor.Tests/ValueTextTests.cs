public class ValueTextTests
{
    [Fact]
    public void Formats_values_and_missing_values()
    {
        Assert.Equal("23%", ValueText.Percent(23.4));
        Assert.Equal("100%", ValueText.Percent(100));
        Assert.Equal("–", ValueText.Percent(null));
        Assert.Equal("48°", ValueText.Temperature(47.6));
        Assert.Equal("–", ValueText.Temperature(null));
    }

    [Theory]
    [InlineData(MetricKind.Cpu, "CPU:")]
    [InlineData(MetricKind.Gpu, "GPU:")]
    [InlineData(MetricKind.Ram, "RAM:")]
    public void Label_ends_with_a_colon(MetricKind kind, string expected) => Assert.Equal(expected, StripEntry.For(kind).Label);

    [Theory]
    [InlineData(10.0, 0.0)]
    [InlineData(20.0, 0.0)]
    [InlineData(40.0, 50.0)]
    [InlineData(60.0, 100.0)]
    [InlineData(70.0, 100.0)]
    [InlineData(null, null)]
    public void Temperature_graph_goes_from_20_degrees_to_the_limit(double? celsius, double? share) => Assert.Equal(share, LoadMath.TemperaturePercent(celsius, 60));
}
