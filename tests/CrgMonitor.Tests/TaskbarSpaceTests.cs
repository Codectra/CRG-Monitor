public class TaskbarSpaceTests
{
    private const StripPlacement Start = StripPlacement.TaskbarStart, Center = StripPlacement.TaskbarCenter, End = StripPlacement.TaskbarEnd;

    /// <summary>Windows 11 with icons in the middle, the arrow starts at 2345.</summary>
    private static readonly Stretch[] Centered = [new(838, 883), new(885, 1105), new(1107, 1151), new(1151, 1723), new(2345, 2377), new(2377, 2421), new(2425, 2544), new(2548, 2560)];
    /// <summary>The same with the weather and with icons at the left end.</summary>
    private static readonly Stretch[] Left = [new(0, 45), new(47, 900), new(2200, 2340), new(2345, 2560)];

    private static (int Start, int End) Find(StripPlacement placement, Stretch[] taken, int length, int least = 200)
    {
        var free = TaskbarSpace.Find(placement, 2560, taken, clock: 2345, least);
        int at = free.Place(placement, length, 2560);
        return (at, at + length);
    }

    [Theory]
    [InlineData(Start, 0)]
    [InlineData(Center, 1723)] // as far from the middle as on the left, but closer to the clock
    [InlineData(End, 2345 - 400)]
    public void Next_to_icons_in_the_middle(StripPlacement placement, int start) => Assert.Equal((start, start + 400), Find(placement, Centered, 400));

    [Theory]
    [InlineData(Start, 900)]
    [InlineData(Center, 1080)]
    [InlineData(End, 2200 - 400)]
    public void Next_to_icons_on_the_left(StripPlacement placement, int start) => Assert.Equal((start, start + 400), Find(placement, Left, 400));

    [Fact]
    public void In_the_middle_it_moves_only_as_far_as_the_icons_need()
    {
        Assert.Equal((1200, 1600), Find(Center, [new(0, 1200)], 400));
        Assert.Equal((900, 1300), Find(Center, [new(1300, 1900)], 400));
    }

    /// <summary>Icons in the middle move the free places on both sides by the same distance, give or take a pixel.</summary>
    [Fact]
    public void In_the_middle_it_does_not_jump_from_one_side_of_the_icons_to_the_other()
    {
        for (int half = 100; half < 860; half++)
            Assert.Equal(1280 + half + half % 2, Find(Center, [new(1280 - half, 1280 + half + half % 2)], 200).Start);
    }

    [Fact]
    public void A_gap_that_is_too_small_is_not_used()
    {
        Assert.Equal(300, Find(Start, [new(0, 100), new(299, 300)], 200).Start);
        Assert.Equal(100, Find(Start, [new(0, 100), new(300, 400)], 200).Start);
    }

    [Theory]
    [InlineData(Start)]
    [InlineData(Center)]
    [InlineData(End)]
    public void On_a_full_taskbar_it_is_as_small_as_it_can_be_and_next_to_the_clock(StripPlacement placement) =>
        Assert.Equal(new Stretch(2145, 2345), TaskbarSpace.Find(placement, 2560, [new(0, 2300)], clock: 2345, least: 200));

    [Fact]
    public void Nothing_known_about_the_icons_leaves_everything_up_to_the_clock()
    {
        Assert.Equal(new Stretch(0, 2345), TaskbarSpace.Find(End, 2560, [], clock: 2345, least: 200));
        Assert.Equal((1080, 1480), Find(Center, [], 400));
    }

    [Theory]
    [InlineData(Start)]
    [InlineData(Center)]
    [InlineData(End)]
    public void It_never_starts_outside_of_the_taskbar(StripPlacement placement)
    {
        var free = TaskbarSpace.Find(placement, 100, [new(0, 100)], clock: 60, least: 200);
        Assert.Equal(0, free.Place(placement, 200, 100));
    }

    /// <summary>Stretches from Windows can overlap, reach over the end or come in any order.</summary>
    [Fact]
    public void Whatever_is_taken_nothing_is_covered_when_there_is_a_place()
    {
        var random = new Random(5);
        for (int round = 0; round < 2000; round++)
        {
            var taken = Enumerable.Range(0, random.Next(8)).Select(_ => random.Next(-50, 1000)).Select(at => new Stretch(at, at + random.Next(1, 200))).ToArray();
            int clock = random.Next(700, 1000), least = random.Next(20, 200);
            bool IsFree(int at) => at >= 0 && at + least <= clock && !taken.Any(one => one.Start < at + least && at < one.End);
            bool possible = Enumerable.Range(0, 1000).Any(IsFree);
            foreach (var placement in (StripPlacement[])[Start, Center, End])
            {
                var free = TaskbarSpace.Find(placement, 1000, taken, clock, least);
                Assert.True(free.Length >= least);
                Assert.Equal(possible, IsFree(free.Place(placement, least, 1000)));
                if (possible) Assert.DoesNotContain(taken, one => one.Start < free.End && free.Start < one.End);
            }
        }
    }
}
