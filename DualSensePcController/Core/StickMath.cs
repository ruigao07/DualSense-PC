namespace DualSensePcController.Core;

readonly record struct Axes(byte LeftX, byte LeftY, byte RightX, byte RightY, byte L2, byte R2);

static class StickMath
{
    public const int Center = 128;
    public const int Deadzone = 24;

    public static (int X, int Y) Deflection(byte rawX, byte rawY)
    {
        var x = rawX - Center;
        var y = rawY - Center;
        if (x * x + y * y < Deadzone * Deadzone)
            return (0, 0);
        return (x * 100 / Center, y * 100 / Center);
    }
}

sealed class TriggerLatch
{
    public const byte Fire = 180;
    public const byte Reset = 50;

    bool fired;

    public bool Pull(byte analog)
    {
        if (analog < Reset)
            fired = false;
        if (fired || analog < Fire)
            return false;
        fired = true;
        return true;
    }
}

sealed class PsWatch
{
    public const int ShortPressMs = 700;

    bool down;
    long at;

    public void Seed(bool pressed) => down = pressed;

    public bool Released(bool pressed, long nowMs)
    {
        if (pressed)
        {
            if (!down)
            {
                down = true;
                at = nowMs;
            }

            return false;
        }

        if (!down)
            return false;
        down = false;
        var held = nowMs - at;
        return held > 0 && held < ShortPressMs;
    }
}
