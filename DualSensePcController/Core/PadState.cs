namespace DualSensePcController.Core;

public enum BrowserAction
{
    OpenBrowser,
    NewTab,
    CloseTab,
    PreviousTab,
    NextTab,
    Back,
    Forward,
    Refresh,
    ZoomOut,
    ZoomIn,
    Activate,
    Delete
}

public enum PadButton
{
    Options,
    Square,
    Up,
    Down,
    Left,
    L2,
    Right,
    R2,
    Cross,
    Triangle,
    Circle,
    L1,
    R1,
    Create,
    L3,
    R3,
    PS,
    Touch
}

readonly record struct PadState(
    bool Options,
    bool Square,
    bool Up,
    bool Down,
    bool Left,
    bool L2,
    bool Right,
    bool R2,
    bool Cross,
    bool Triangle = false,
    bool Circle = false,
    bool L1 = false,
    bool R1 = false,
    bool Create = false,
    bool L3 = false,
    bool R3 = false,
    bool PS = false,
    bool Touch = false)
{
    public static PadState Released { get; } = new(false, false, false, false, false, false, false, false, false);

    public bool IsDown(PadButton button) => button switch
    {
        PadButton.Options => Options,
        PadButton.Square => Square,
        PadButton.Up => Up,
        PadButton.Down => Down,
        PadButton.Left => Left,
        PadButton.L2 => L2,
        PadButton.Right => Right,
        PadButton.R2 => R2,
        PadButton.Cross => Cross,
        PadButton.Triangle => Triangle,
        PadButton.Circle => Circle,
        PadButton.L1 => L1,
        PadButton.R1 => R1,
        PadButton.Create => Create,
        PadButton.L3 => L3,
        PadButton.R3 => R3,
        PadButton.PS => PS,
        PadButton.Touch => Touch,
        _ => false
    };
}

readonly record struct Fired(BrowserAction? Action, string ButtonId, PadButton Button);

readonly record struct Press(PadButton Button, BrowserAction? Action);
