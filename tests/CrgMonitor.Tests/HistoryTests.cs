public class HistoryTests
{
    [Fact]
    public void Keeps_the_newest_values_oldest_first()
    {
        var h = new History(3);
        Assert.Equal(0, h.Count);
        h.Add(1); h.Add(null); h.Add(3); h.Add(4);
        Assert.Equal(3, h.Count);
        Assert.Null(h[0]);
        Assert.Equal(3, h[1]);
        Assert.Equal(4, h[2]);
    }
}
