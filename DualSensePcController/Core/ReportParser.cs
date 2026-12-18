namespace DualSensePcController.Core;

static class ReportParser
{
    public static Axes ReadAxes(ReadOnlySpan<byte> report)
    {
        if (report.Length < 8 || (report[0] != 0x01 && report[0] != 0x31))
            return default;
        var shift = report[0] == 0x31 ? 1 : 0;
        if (report.Length < 7 + shift)
            return default;
        return new Axes(
            report[1 + shift],
            report[2 + shift],
            report[3 + shift],
            report[4 + shift],
            report[5 + shift],
            report[6 + shift]);
    }

    public static PadState Parse(ReadOnlySpan<byte> report)
    {
        if (report.Length < 11 || (report[0] != 0x01 && report[0] != 0x31))
            return PadState.Released;

        // USB report 0x01 keeps the id at [0]. Bluetooth 0x31 has one extra byte after the id.
        var buttons = report[0] == 0x31 ? 9 : 8;
        if (report.Length <= buttons + 1)
            return PadState.Released;

        var face = report[buttons];
        var misc = report[buttons + 1];
        var misc2 = report.Length > buttons + 2 ? report[buttons + 2] : (byte)0;
        var hat = face & 0x0F;

        return new PadState(
            Options: (misc & 0x20) != 0,
            Square: (face & 0x10) != 0,
            Up: hat == 0,
            Down: hat == 4,
            Left: hat == 6,
            L2: (misc & 0x04) != 0,
            Right: hat == 2,
            R2: (misc & 0x08) != 0,
            Cross: (face & 0x20) != 0,
            Triangle: (face & 0x80) != 0,
            Circle: (face & 0x40) != 0,
            L1: (misc & 0x01) != 0,
            R1: (misc & 0x02) != 0,
            Create: (misc & 0x10) != 0,
            L3: (misc & 0x40) != 0,
            R3: (misc & 0x80) != 0,
            PS: (misc2 & 0x01) != 0,
            Touch: (misc2 & 0x02) != 0);
    }
}
