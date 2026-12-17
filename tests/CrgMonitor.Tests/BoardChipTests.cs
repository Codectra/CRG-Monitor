using Chip = FakeSuperIo.Chip;

/// <summary>Chips from Nuvoton and ITE other than the one that FakeBoard pretends to be.</summary>
public class BoardChipTests
{
    private static double?[] Read(FakeSuperIo board) => new BoardSensors(board).Update(0);

    [Theory]
    [InlineData(0xC562, 7)] // NCT6779
    [InlineData(0xC803, 7)] // NCT6791
    [InlineData(0xC911, 7)] // NCT6792
    [InlineData(0xC913, 7)]
    [InlineData(0xD121, 7)] // NCT6793
    [InlineData(0xD352, 7)] // NCT6795
    [InlineData(0xD423, 7)] // NCT6796
    [InlineData(0xD42A, 7)]
    [InlineData(0xD451, 7)] // NCT6797
    [InlineData(0xD42B, 8)] // NCT6798
    [InlineData(0xD802, 9)] // NCT6799
    [InlineData(0xD806, 9)] // NCT6701
    public void Reads_nuvoton_chips_with_banks(int id, int inputs)
    {
        var chip = new Chip(id) { PortsLocked = id != 0xC562 }.Set(0x490, 31).Set(0x491, 36).Set(0x492, 28).Set(0x493, 127).Set(0x494, 0x80).Set(0x495, 0).Set(0x401, 52).Set(0x496, 25).Set(0x4A2, 27);
        if (id != 0xD806) chip.Signed(); // that one is not known to have the number of its maker
        var sensors = new BoardSensors(new FakeSuperIo(chip));
        double?[] expected = [31, 36, 28, null, null, null, 52, 25, 27];
        Assert.Equal([.. expected[..inputs], .. new double?[BoardSensors.Count - inputs]], sensors.Update(0));
        string?[] names = ["System", "CPU socket", "Auxiliary 0", "Auxiliary 1", "Auxiliary 2", "Auxiliary 3", "Chipset", "Auxiliary 4", "Auxiliary 5"];
        Assert.Equal([.. names[..inputs], .. new string?[BoardSensors.Count - inputs]], sensors.Sources.Select(BoardSensors.SourceName));
        Assert.Equal([id], sensors.ChipIds);
    }

    [Theory]
    [InlineData(0xB471)]
    [InlineData(0xC333)]
    public void Finds_where_the_firmware_put_the_inputs_of_older_nuvoton_chips(int id)
    {
        var chip = new Chip(id).Signed().Set(0x621, 0x01).Set(0x027, 33)  // system
            .Set(0x100, 0xE2).Set(0x073, 41)                              // CPU socket, with flags in the other bits
            .Set(0x200, 0x02).Set(0x075, 99)                              // the same input again
            .Set(0x622, 0x05).Set(0x150, 60);                             // something else
        var sensors = new BoardSensors(new FakeSuperIo(chip));
        Assert.Equal([33, 41, null], sensors.Update(0).Take(3));
        Assert.Equal(["System", "CPU socket", null], sensors.Sources.Take(3).Select(BoardSensors.SourceName));
    }

    [Fact]
    public void A_nuvoton_chip_stays_as_it_was()
    {
        var chip = new Chip(0xD42B).Signed().Set(0x490, 31);
        var board = new FakeSuperIo(chip);
        Read(board);
        Assert.Equal((false, 0, false, 0), (chip.IsOpen, chip.Bank, board.Locked, board.ConfigWrites));
    }

    [Fact]
    public void The_bank_is_written_as_little_as_possible()
    {
        var chip = new Chip(0xD42B).Signed().Set(0x490, 31);
        var sensors = new BoardSensors(new FakeSuperIo(chip));
        sensors.Update(0);
        chip.BankWrites = 0;
        chip.Bank = 3; // left there by another program
        Assert.Equal(31, sensors.Update(2000)[0]);
        Assert.Equal((2, 0), (chip.BankWrites, chip.Bank)); // the bank with the temperatures, and back to the first one
    }

    [Fact]
    public void Hidden_ports_are_made_visible_after_every_search()
    {
        var chip = new Chip(0xD42B) { PortsLocked = true }.Signed().Set(0x490, 31);
        var board = new FakeSuperIo(chip);
        var sensors = new BoardSensors(board);
        Assert.Equal(31, sensors.Update(0)[0]);
        Assert.Equal(1, board.ConfigWrites);
        chip.PortsLocked = true; // the firmware does it again when the PC wakes up
        sensors.Reset();
        Assert.Equal(31, sensors.Update(0)[0]);
    }

    [Theory]
    [InlineData(0xC562)]
    [InlineData(0xB471)]
    [InlineData(0xC333)]
    public void A_chip_that_cannot_hide_its_ports_is_never_changed(int id)
    {
        var chip = new Chip(id) { PortsLocked = true }.Signed().Set(0x490, 31);
        var board = new FakeSuperIo(chip);
        Assert.All(Read(board), Assert.Null);
        Assert.Equal(0, board.ConfigWrites);
    }

    [Theory]
    [InlineData(0x0297, true)] // some ASUS firmware sets the lowest bits
    [InlineData(0x0000, false)]
    [InlineData(0x0007, false)]
    [InlineData(0xFFF8, false)]
    public void The_lowest_bits_of_the_address_are_ignored(int reported, bool works)
    {
        var board = new AddressOverride(new FakeSuperIo(new Chip(0xD802).Signed().Set(0x490, 31)), (ushort)reported);
        Assert.Equal(works ? 31 : null, new BoardSensors(board).Update(0)[0]);
    }

    [Fact]
    public void A_chip_without_the_number_of_its_maker_is_not_read()
    {
        Assert.All(Read(new(new Chip(0xD42B).Set(0x490, 31))), Assert.Null);
        Assert.All(Read(new(new Chip(0x8688).Set(0x29, 31))), Assert.Null);
    }

    [Theory]
    [InlineData(0x8620, 6)]
    [InlineData(0x8628, 6)]
    [InlineData(0x8686, 6)]
    [InlineData(0x8688, 6)]
    [InlineData(0x8689, 6)]
    [InlineData(0x8696, 6)]
    [InlineData(0x8655, 6)]
    [InlineData(0x8665, 6)]
    [InlineData(0x8622, 4)]
    [InlineData(0x8613, 3)]
    [InlineData(0x8607, 3)]
    [InlineData(0x8625, 3)]
    [InlineData(0x8728, 3)]
    [InlineData(0x8772, 3)]
    [InlineData(0x8712, 3)]
    [InlineData(0x8638, 2)]
    public void Reads_ite_chips(int id, int inputs)
    {
        var chip = new Chip(id).Signed();
        if (id is not (0x8655 or 0x8665)) chip.Set(0x77, 0b11_10_10); // inputs 4 to 6 are temperatures, the two chips do not have this register
        for (int i = 0; i < 8; i++) chip.Set(0x29 + i, 30 + i);
        var sensors = new BoardSensors(new FakeSuperIo(chip));
        Assert.Equal(Enumerable.Range(0, BoardSensors.Count).Select(i => i < inputs ? 30.0 + i : (double?)null), sensors.Update(0));
        Assert.All(sensors.Sources, source => Assert.Equal(0, source));
        Assert.False(chip.IsOpen);
    }

    [Fact]
    public void Unconnected_ite_inputs_are_unknown() =>
        Assert.Equal([40, null, null], Read(new(new Chip(0x8728).Signed().Set(0x29, 40).Set(0x2A, 0x80).Set(0x2B, 127))).Take(3));

    [Theory]
    [InlineData(0b00_00_00, null, null, null)]
    [InlineData(0b01_10_01, null, 35.0, null)] // 1 means a voltage
    [InlineData(0b10_01_11, 34.0, null, 36.0)]
    public void Ite_inputs_that_measure_voltage_are_not_temperatures(int kinds, double? fourth, double? fifth, double? sixth)
    {
        var chip = new Chip(0x8689).Signed().Set(0x77, kinds).Set(0x29, 31).Set(0x2C, 34).Set(0x2D, 35).Set(0x2E, 36);
        Assert.Equal([31, null, null, fourth, fifth, sixth], Read(new(chip)).Take(6));
    }

    [Theory]
    [InlineData(0x8655)]
    [InlineData(0x8665)]
    public void Returns_to_the_first_bank_of_two_ite_chips(int id)
    {
        var chip = new Chip(id).Signed().Set(0x29, 40);
        var sensors = new BoardSensors(new FakeSuperIo(chip));
        Assert.Equal(40, sensors.Update(0)[0]);
        Assert.Equal(0, chip.BankWrites);
        chip.Bank = 1;
        Assert.Equal(40, sensors.Update(2000)[0]);
        Assert.Equal((0, 1), (chip.Bank, chip.BankWrites));
    }

    [Theory]
    [InlineData(0x8625)]
    [InlineData(0x8686)]
    [InlineData(0x8688)]
    [InlineData(0x8689)]
    [InlineData(0x8696)]
    [InlineData(0x8698)]
    public void Waits_until_the_other_ite_chips_return_to_the_first_bank(int id)
    {
        var chip = new Chip(id).Signed().Set(0x29, 40).Set(0x129, 99);
        var sensors = new BoardSensors(new FakeSuperIo(chip));
        Assert.Equal(40, sensors.Update(0)[0]);
        (chip.Bank, chip.Registers[0x29]) = (1, 45);
        Assert.Equal(40, sensors.Update(2000)[0]); // the last known value, not the one from the other bank
        chip.Bank = 0;
        Assert.Equal(45, sensors.Update(4000)[0]);
        Assert.Equal(0, chip.BankWrites);
    }

    [Theory]
    [InlineData(0x8883)] // a bridge in front of the second chip
    [InlineData(0x8688)]
    [InlineData(0x8699)]
    public void An_ite_chip_in_the_second_slot_is_never_closed(int id)
    {
        var chip = new Chip(id) { OpenedBy = ChipKeys.Ite }.Signed().Set(0x29, 40);
        var sensors = new BoardSensors(new FakeSuperIo(null, chip)); // closing it would fail the test
        Assert.Equal(id == 0x8688 ? 40 : null, sensors.Update(0)[0]);
        Assert.Equal([id], sensors.ChipIds);
    }

    [Fact]
    public void A_chip_that_is_switched_off_does_not_count_as_found()
    {
        FakeSuperIo.Chip silent = new(0xD806), other = new Chip(0xD42B).Signed().Set(0x490, 31);
        foreach (var (register, _) in (ReadOnlySpan<(int, int)>)[(0x490, 0), (0x491, 0), (0x492, 0), (0x493, 0), (0x494, 0), (0x495, 0), (0x401, 0), (0x496, 0), (0x4A2, 0)])
            silent.Set(register, 0xFF);
        Assert.Equal(31, Read(new(silent, other))[0]);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Boards_with_two_ite_chips_show_both(bool leftOpen)
    {
        Chip first = new Chip(0x8689, 0x0A40).Signed().Set(0x77, 0x30).Set(0x29, 31).Set(0x2E, 36), second = new Chip(0x8695, 0x0A60) { IsOpen = leftOpen }.Signed().Set(0x29, 41).Set(0x2B, 43);
        FakeSuperIo access = new(first, second), other = new(first, second);
        var sensors = new BoardSensors(access, other);
        for (long now = 0; now < 10_000; now += 1000)
            Assert.Equal([31, null, null, null, null, 36, 41, null, 43, null, null], sensors.Update(now));
        Assert.Equal([0x8689, 0x8695], sensors.ChipIds);
        Assert.Equal((false, true), (first.IsOpen, second.IsOpen)); // the second one breaks the board when it is closed
        Assert.Equal((1, 0), (access.Searches, other.Searches));
    }

    [Fact]
    public void The_same_chip_in_both_slots_is_read_once()
    {
        var chip = new Chip(0x8705).Signed().Set(0x29, 40);
        Assert.Equal([40, null, null, null], new BoardSensors(new FakeSuperIo(chip, chip), new FakeSuperIo(chip, chip)).Update(0).Take(4));
    }

    [Fact]
    public void A_second_chip_is_not_looked_for_next_to_a_nuvoton()
    {
        var second = new FakeSuperIo();
        Assert.Equal(31, new BoardSensors(new FakeSuperIo(new Chip(0xD42B).Signed().Set(0x490, 31)), second).Update(0)[0]);
        Assert.False(second.Locked);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void Finds_a_chip_in_either_slot(int slot)
    {
        Chip nuvoton = new Chip(0xD42B).Signed().Set(0x490, 31), ite = new Chip(0x8688).Signed().Set(0x29, 31);
        Assert.Equal(31, Read(slot == 0 ? new(nuvoton) : new(null, nuvoton))[0]);
        Assert.Equal(31, Read(slot == 0 ? new(ite) : new(null, ite))[0]);
    }

    [Theory]
    [InlineData(0xC452, ChipKeys.Nuvoton)]
    [InlineData(0x1106, ChipKeys.Nuvoton)]
    [InlineData(0x8699, ChipKeys.Ite)]
    [InlineData(0x5571, ChipKeys.Ite)]
    [InlineData(0x8542, ChipKeys.Smsc)] // opens on a part of the keys of ITE
    [InlineData(0x4D01, ChipKeys.Smsc)]
    internal void Unknown_chips_are_reported_but_not_read(int id, ChipKeys openedBy)
    {
        var chip = new Chip(id) { OpenedBy = openedBy };
        var sensors = new BoardSensors(new FakeSuperIo(chip));
        for (long now = 0; now < 600_000; now += 1000) Assert.All(sensors.Update(now), Assert.Null);
        Assert.Equal([id], sensors.ChipIds);
        Assert.Equal((0, false), (chip.Reads, chip.IsOpen));
    }

    /// <summary>
    /// Whatever goes wrong with a single access, nothing else than usual may be written and no value from another bank may be shown.
    /// The pretend board checks every write.
    /// </summary>
    [Theory]
    [InlineData(0xD42B, false)]
    [InlineData(0xD42B, true)]
    [InlineData(0xC333, false)]
    [InlineData(0xD806, true)]
    [InlineData(0x8688, false)]
    [InlineData(0x8665, true)]
    [InlineData(0x8695, false)]
    public void Failed_accesses_never_lead_to_a_wrong_write_or_value(int id, bool needsWrite)
    {
        for (int operation = 0; ; operation++)
        {
            int total = 0;
            foreach (bool refused in (bool[])[true, false])
            {
                var chip = new Chip(id).Set(0x490, 31).Set(0x621, 1).Set(0x027, 31).Set(0x29, 31);
                if (id != 0xD806) chip.Signed();
                foreach (int elsewhere in (int[])[0x090, 0x091, 0x092, 0x093, 0x001, 0x0A2, 0x127, 0x227, 0x129]) chip.Set(elsewhere, 99);
                if (chip.IsIte) chip.Bank = needsWrite ? 1 : 0;
                else chip.PortsLocked = needsWrite;
                var board = new FakeSuperIo(chip);
                if (refused) board.Refused = operation; else board.Unanswered = operation;
                var sensors = new BoardSensors(board);
                for (long now = 0; now <= 120_000; now += 2000) Assert.DoesNotContain(99, sensors.Update(now));
                Assert.Equal(31, sensors.Update(122_000)[0]); // and it recovers
                total = board.Operations;
            }
            if (operation > Math.Min(total, 200)) break;
        }
    }

    /// <summary>A chip whose setting with the address differs from where it really is.</summary>
    private sealed class AddressOverride(FakeSuperIo board, ushort reported) : IBoardPorts
    {
        private int _index;

        public bool Lock() => board.Lock();
        public void Unlock() => board.Unlock();
        public bool SelectSlot(int slot) => board.SelectSlot(slot);
        public bool AllowChipPorts() => board.AllowChipPorts();

        public byte? Read(ushort port) => (port, _index) switch
        {
            (0x2F, 0x60) => (byte)(reported >> 8),
            (0x2F, 0x61) => (byte)reported,
            _ => board.Read(port),
        };

        public bool Write(ushort port, byte value)
        {
            if (port == 0x2E) _index = value;
            return board.Write(port, value);
        }
    }
}
