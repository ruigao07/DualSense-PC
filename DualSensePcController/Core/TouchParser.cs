namespace DualSensePcController.Core;

readonly record struct TouchContact(bool Active, int Id, int X, int Y)
{
    public static TouchContact Empty { get; } = new(false, 0, 0, 0);
}

readonly record struct TouchFrame(TouchContact First, TouchContact Second, bool Clicked);

static class TouchParser
{
    public static TouchFrame Parse(ReadOnlySpan<byte> report)
    {
        if (report.Length < 11 || (report[0] != 0x01 && report[0] != 0x31))
            return new TouchFrame(TouchContact.Empty, TouchContact.Empty, false);

        var shift = report[0] == 0x31 ? 1 : 0;
        var clicked = report.Length > 10 + shift && (report[10 + shift] & 0x02) != 0;
        var touch = 33 + shift;
        if (report.Length < touch + 8)
            return new TouchFrame(TouchContact.Empty, TouchContact.Empty, clicked);

        return new TouchFrame(Read(report, touch), Read(report, touch + 4), clicked);
    }

    static TouchContact Read(ReadOnlySpan<byte> report, int offset)
    {
        var contact = report[offset];
        if ((contact & 0x80) != 0)
            return TouchContact.Empty;

        var x = report[offset + 1] | ((report[offset + 2] & 0x0F) << 8);
        var y = ((report[offset + 2] & 0xF0) >> 4) | (report[offset + 3] << 4);
        return new TouchContact(true, contact & 0x7F, x, y);
    }
}
