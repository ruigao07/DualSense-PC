namespace DualSensePcController.Core;

enum TrackKind
{
    Move,
    LeftDown,
    LeftUp,
    Wheel,
    HWheel,
    ZoomIn,
    ZoomOut,
    CloseTab
}

readonly record struct TrackEvent(TrackKind Kind, int X, int Y);

sealed class Trackpad
{
    public const int TapSlop = 40;
    public const int TapMs = 280;
    public const int ScrollStep = 36;
    public const int PinchStep = 150;

    bool havePrimary;
    int primaryId;
    int lastX;
    int lastY;
    int originX;
    int originY;
    long primaryDownMs;
    bool primaryMoved;
    bool primaryClicked;

    bool havePair;
    int originDist;
    int lastMidX;
    int lastMidY;
    int originMidX;
    int originMidY;
    long pairDownMs;
    bool pairMoved;
    int scrollRemX;
    int scrollRemY;

    bool armClick;
    bool pendingTwoTap;
    long pendingSince;

    public void Reset()
    {
        havePrimary = false;
        havePair = false;
        armClick = false;
        primaryClicked = false;
        pendingTwoTap = false;
        scrollRemX = 0;
        scrollRemY = 0;
    }

    public List<TrackEvent> Update(TouchFrame frame, bool allow, bool ownClick, long nowMs)
    {
        var events = new List<TrackEvent>();
        if (!allow)
        {
            if (armClick)
                events.Add(new TrackEvent(TrackKind.LeftUp, 0, 0));
            Reset();
            return events;
        }

        if (frame.Clicked)
            primaryClicked = true;
        if (ownClick)
            HoldClick(frame.Clicked, events);

        var count = (frame.First.Active ? 1 : 0) + (frame.Second.Active ? 1 : 0);
        if (count >= 2)
        {
            pendingTwoTap = false;
            havePrimary = false;
            UpdatePair(frame.First, frame.Second, nowMs, events);
            return events;
        }

        if (havePair)
            EndPair(count == 0, frame.Clicked, nowMs, events);

        if (count == 1)
            UpdateOne(frame.First.Active ? frame.First : frame.Second, frame.Clicked, nowMs, events);
        else if (havePrimary)
            EndOne(nowMs, events);

        return events;
    }

    void HoldClick(bool clicked, List<TrackEvent> events)
    {
        if (clicked && !armClick)
        {
            armClick = true;
            primaryClicked = true;
            events.Add(new TrackEvent(TrackKind.LeftDown, 0, 0));
        }
        else if (!clicked && armClick)
        {
            armClick = false;
            events.Add(new TrackEvent(TrackKind.LeftUp, 0, 0));
        }
    }

    void UpdateOne(TouchContact finger, bool clicked, long nowMs, List<TrackEvent> events)
    {
        if (!havePrimary || primaryId != finger.Id)
        {
            havePrimary = true;
            primaryId = finger.Id;
            originX = lastX = finger.X;
            originY = lastY = finger.Y;
            primaryDownMs = pendingTwoTap ? pendingSince : nowMs;
            primaryMoved = false;
            primaryClicked = armClick || clicked;
            return;
        }

        var dx = finger.X - lastX;
        var dy = finger.Y - lastY;
        lastX = finger.X;
        lastY = finger.Y;
        if (Distance(finger.X - originX, finger.Y - originY) > TapSlop)
            primaryMoved = true;
        if (dx != 0 || dy != 0)
            events.Add(new TrackEvent(TrackKind.Move, dx, dy));
    }

    void EndOne(long nowMs, List<TrackEvent> events)
    {
        var tap = havePrimary && !primaryMoved && !primaryClicked && nowMs - primaryDownMs <= TapMs;
        if (tap && pendingTwoTap)
            events.Add(new TrackEvent(TrackKind.CloseTab, 0, 0));
        else if (tap)
        {
            events.Add(new TrackEvent(TrackKind.LeftDown, 0, 0));
            events.Add(new TrackEvent(TrackKind.LeftUp, 0, 0));
        }

        havePrimary = false;
        pendingTwoTap = false;
        primaryClicked = false;
    }

    void UpdatePair(TouchContact a, TouchContact b, long nowMs, List<TrackEvent> events)
    {
        var dist = Distance(a.X - b.X, a.Y - b.Y);
        var midX = (a.X + b.X) / 2;
        var midY = (a.Y + b.Y) / 2;
        if (!havePair)
        {
            havePair = true;
            originDist = dist;
            originMidX = lastMidX = midX;
            originMidY = lastMidY = midY;
            pairDownMs = nowMs;
            pairMoved = false;
            scrollRemX = 0;
            scrollRemY = 0;
            return;
        }

        var grown = dist - originDist;
        var midTravel = Distance(midX - originMidX, midY - originMidY);
        if (midTravel > TapSlop || Math.Abs(grown) > 70)
            pairMoved = true;

        if (grown >= PinchStep)
        {
            events.Add(new TrackEvent(TrackKind.ZoomIn, 0, 0));
            originDist = dist;
            pairMoved = true;
        }
        else if (-grown >= PinchStep)
        {
            events.Add(new TrackEvent(TrackKind.ZoomOut, 0, 0));
            originDist = dist;
            pairMoved = true;
        }
        else if (Math.Abs(grown) <= midTravel)
        {
            scrollRemX += midX - lastMidX;
            scrollRemY += midY - lastMidY;
            Drain(1, 0, TrackKind.HWheel, events, ref scrollRemX);
            Drain(0, -1, TrackKind.Wheel, events, ref scrollRemY);
        }

        lastMidX = midX;
        lastMidY = midY;
    }

    void EndPair(bool bothUp, bool clicked, long nowMs, List<TrackEvent> events)
    {
        if (bothUp && !pairMoved && nowMs - pairDownMs <= TapMs)
            events.Add(new TrackEvent(TrackKind.CloseTab, 0, 0));
        else if (!bothUp && !pairMoved && nowMs - pairDownMs <= TapMs)
        {
            pendingTwoTap = true;
            pendingSince = pairDownMs;
            primaryClicked = clicked;
        }

        havePair = false;
    }

    static void Drain(int signX, int signY, TrackKind kind, List<TrackEvent> events, ref int remainder)
    {
        var emitted = 0;
        while (remainder >= ScrollStep && emitted < 6)
        {
            events.Add(new TrackEvent(kind, signX, signY));
            remainder -= ScrollStep;
            emitted++;
        }

        while (remainder <= -ScrollStep && emitted < 6)
        {
            events.Add(new TrackEvent(kind, -signX, -signY));
            remainder += ScrollStep;
            emitted++;
        }
    }

    static int Distance(int x, int y)
    {
        var square = (long)x * x + (long)y * y;
        return (int)Math.Sqrt(square);
    }
}
