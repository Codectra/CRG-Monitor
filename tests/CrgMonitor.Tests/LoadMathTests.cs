public class LoadMathTests
{
    [Fact]
    public void Cpu_load_excludes_idle_time_counted_in_kernel_time() =>
        Assert.Equal(50, LoadMath.CpuPercent(new(0, 0, 0), new(50, 60, 40)));

    [Fact]
    public void Cpu_load_is_unknown_without_progress_or_after_counters_go_back()
    {
        Assert.Null(LoadMath.CpuPercent(new(50, 60, 40), new(50, 60, 40)));
        Assert.Null(LoadMath.CpuPercent(new(50, 60, 40), new(10, 20, 10)));
        Assert.Null(LoadMath.CpuPercent(new(50, 60, 40), new(40, 80, 60)));
    }

    [Fact]
    public void Gpu_node_load_is_running_time_over_elapsed_time()
    {
        Assert.Equal(50, LoadMath.NodePercent(0, 5_000_000, 10_000_000));
        Assert.Equal(100, LoadMath.NodePercent(0, 11_000_000, 10_000_000));
        Assert.Null(LoadMath.NodePercent(10, 5, 10_000_000));
        Assert.Null(LoadMath.NodePercent(0, 5, 0));
    }

    [Theory]
    [InlineData(2.0, 5.0, 0)]
    [InlineData(2.0, 50.0, 1)]
    [InlineData(45.0, 50.0, 0)]
    [InlineData(null, null, 0)]
    [InlineData(null, 30.0, 1)]
    public void Gpu_choice_stays_on_the_primary_unless_another_is_clearly_busier(
        double? first, double? second, int expected) =>
        Assert.Equal(expected, LoadMath.PickGpu([first, second], 0));

    [Fact]
    public void Gpu_choice_without_any_gpu_is_the_primary() => Assert.Equal(0, LoadMath.PickGpu([], 0));
}
