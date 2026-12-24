namespace TypelessCore.Tests;

/// <summary>WO-215: which rows a long list makes, and which it re-uses (Windows' BoundedList).</summary>
public class ListRowsTests
{
    private static readonly double[] Heights = [10, 10, 30, 10, 10];

    [Theory]
    [InlineData(0, 10, 0, 1)]
    [InlineData(0, 10.5, 0, 2)]
    [InlineData(10, 20, 1, 2)]
    [InlineData(25, 30, 2, 3)]
    [InlineData(-50, 1000, 0, 5)]
    [InlineData(45, 1000, 2, 5)]
    [InlineData(70, 90, 5, 5)]
    [InlineData(-20, 0, 0, 0)]
    public void WithinSaysTheRowsOfWhichAnyPartIsThere(double top, double bottom, int from, int to) =>
        Assert.Equal((from, to), ListRows.Within(Heights, top, bottom));

    [Fact]
    public void AnEmptyListHasNoRowsAnywhere() => Assert.Equal((0, 0), ListRows.Within([], 0, 500));

    private static List<ListRows.Held> Held(params int[] rows) => rows.Select(row => new ListRows.Held(row)).ToList();

    [Fact]
    public void TheFirstRowsAreAllNew() =>
        Assert.Equal([new(-1, 0, false), new(-1, 1, false), new(-1, 2, false)], ListRows.Arrange([], [0, 1, 2]));

    [Fact]
    public void NothingChangesWhenTheRowsAreThere() =>
        Assert.Equal([new(0, 4, false), new(1, 5, false)], ListRows.Arrange(Held(4, 5), [4, 5]));

    /// <summary>A turn of the wheel: the row that went out at the top comes in at the foot, and no other is touched.</summary>
    [Fact]
    public void ScrollingByARowMovesOne() =>
        Assert.Equal([new(1, 1, false), new(2, 2, false), new(0, 3, true)], ListRows.Arrange(Held(-1, 1, 2), [1, 2, 3]));

    /// <summary>A keystroke: what's found is shown by the rows that are there, where they are.</summary>
    [Fact]
    public void ASearchShowsOtherWordsInTheSameRows()
    {
        // Of five rows the search keeps the second, now the third of what it found.
        var slots = ListRows.Arrange(Held(-1, 2, -1, -1, -1), [0, 1, 2, 3]);
        Assert.Equal([new(0, 0, false), new(3, 1, true), new(1, 2, false), new(2, 3, false), new(4, -1, false)], slots);
        // None kept: nothing moves at all.
        Assert.All(ListRows.Arrange(Held(-1, -1, -1), [0, 1]), slot => Assert.False(slot.Moves));
    }

    /// <summary>A word that was starred goes to the top: the others stay.</summary>
    [Fact]
    public void ARowThatChangedPlaceIsTheOnlyOneToo()
    {
        var slots = ListRows.Arrange(Held(1, 2, 0, 3), [0, 1, 2, 3]);
        Assert.Equal([2, 0, 1, 3], slots.Select(slot => slot.From));
        Assert.Equal([true, false, false, false], slots.Select(slot => slot.Moves));
    }

    /// <summary>The row the keyboard is in keeps its word, wherever that goes, and one made for its own shows no other.</summary>
    [Fact]
    public void AFixedRowShowsOnlyItsOwn()
    {
        Assert.Equal([new(2, 0, true), new(0, 5, false), new(1, 6, false)],
                     ListRows.Arrange([new(5), new(6), new(0, IsFixed: true)], [0, 5, 6]));
        Assert.Equal([new(0, -1, false), new(-1, 0, false)], ListRows.Arrange([new(-1, IsFixed: true)], [0]));
    }

    /// <summary>Whatever is held and wanted: each row once and in order, each child once, the ones that don't move in their order, and none made while one is free.</summary>
    [Fact]
    public void AlwaysTheWantedRowsInOrder()
    {
        var dice = new Random(215);
        for (var round = 0; round < 3000; round++)
        {
            var wanted = Enumerable.Range(0, 30).Where(_ => dice.Next(3) == 0).ToList();
            var free = new Queue<int>(wanted.Where(_ => dice.Next(2) == 0).OrderBy(row => dice.Next(4) == 0 ? dice.Next(30) : row));
            var held = Enumerable.Range(0, dice.Next(20))
                .Select(_ => new ListRows.Held(dice.Next(2) == 0 && free.Count > 0 ? free.Dequeue() : -1, dice.Next(5) == 0)).ToList();
            var slots = ListRows.Arrange(held, wanted);

            Assert.Equal(wanted, slots.Where(slot => slot.Row >= 0).Select(slot => slot.Row));
            Assert.Equal(Enumerable.Range(0, held.Count), slots.Where(slot => slot.From >= 0).Select(slot => slot.From).Order());
            var staying = slots.Where(slot => slot is { From: >= 0, Moves: false }).Select(slot => slot.From).ToList();
            Assert.Equal(staying.Order(), staying);
            Assert.All(slots.Where(slot => slot.From >= 0 && held[slot.From].IsFixed), slot => Assert.Equal(held[slot.From].Row, slot.Row));
            Assert.DoesNotContain(slots, slot => slot is { From: -1, Row: -1 });
            if (slots.Any(slot => slot.From < 0)) Assert.DoesNotContain(slots, slot => slot.Row < 0 && !held[slot.From].IsFixed);
        }
    }
}
