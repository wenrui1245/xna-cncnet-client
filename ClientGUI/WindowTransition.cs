#nullable enable

using System;

using Microsoft.Xna.Framework;
using Rampastring.XNAUI.XNAControls;

namespace ClientGUI;

/// <summary>Moves a window and its input bounds on the same time-based transition.</summary>
internal sealed class WindowTransition
{
    private readonly XNAControl window;
    private readonly Vector2 offset;
    private readonly float openMilliseconds;
    private readonly float closeMilliseconds;
    private Point restingPosition;
    private Point lastPosition;
    private float elapsed;
    private float start;
    private float target;
    private Action? closed;

    public WindowTransition(XNAControl window, Vector2 offset, float openMilliseconds, float closeMilliseconds)
    {
        this.window = window;
        this.offset = offset;
        this.openMilliseconds = openMilliseconds;
        this.closeMilliseconds = closeMilliseconds;
    }

    public bool Active { get; private set; }
    public bool Closing => Active && target == 0f;
    public float Progress { get; private set; } = 1f;

    public void Open()
    {
        if (Active && !Closing)
            return;

        Start(Active ? Progress : 0f, 1f);
        closed = null;
    }

    public void Close(Action completed)
    {
        if (Closing)
            return;

        Start(Progress, 0f);
        closed = completed;
    }

    private void Start(float from, float to)
    {
        if (!Active || window.ClientRectangle.Location != lastPosition)
            restingPosition = window.ClientRectangle.Location;

        start = from;
        target = to;
        elapsed = 0f;
        Active = true;
        Progress = from;
        ApplyPosition();
    }

    public void Update(GameTime time)
    {
        if (!Active)
            return;

        elapsed += (float)time.ElapsedGameTime.TotalMilliseconds;
        float duration = (Closing ? closeMilliseconds : openMilliseconds) * Math.Max(0.25f, Math.Abs(target - start));
        float timeProgress = MathHelper.Clamp(elapsed / duration, 0f, 1f);
        // Both directions follow the same curve, so a reversal starts from the current position.
        float remaining = 1f - timeProgress;
        float eased = Closing ? timeProgress * timeProgress * timeProgress : 1f - remaining * remaining * remaining;
        Progress = MathHelper.Lerp(start, target, eased);
        ApplyPosition();
        if (timeProgress < 1f)
            return;

        Action? completed = closed;
        Stop();
        completed?.Invoke();
    }

    private void ApplyPosition()
    {
        if (window.ClientRectangle.Location != lastPosition)
            restingPosition = window.ClientRectangle.Location;

        Vector2 movement = offset * (1f - Progress);
        lastPosition = new Point(restingPosition.X + (int)Math.Round(movement.X),
            restingPosition.Y + (int)Math.Round(movement.Y));
        window.ClientRectangle = new Rectangle(lastPosition.X, lastPosition.Y, window.Width, window.Height);
    }

    public void Stop()
    {
        if (Active && window.ClientRectangle.Location == lastPosition)
            window.ClientRectangle = new Rectangle(restingPosition.X, restingPosition.Y, window.Width, window.Height);

        Active = false;
        Progress = 1f;
        closed = null;
    }
}
