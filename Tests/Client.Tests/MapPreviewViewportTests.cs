#nullable enable

using System;
using DTAClient.DXGUI.Multiplayer.GameLobby;
using Microsoft.Xna.Framework;
using Xunit;
using Point = Microsoft.Xna.Framework.Point;
using Rectangle = Microsoft.Xna.Framework.Rectangle;

namespace Client.Tests;

public sealed class MapPreviewViewportTests
{
    private static readonly Rectangle Viewport = new Rectangle(24, 24, 1000, 650);

    private static Vector2 MapLocation(MapPreviewViewport view, Point cursor)
    {
        Rectangle bounds = view.ImageBounds;
        return new Vector2((cursor.X - bounds.X) / (float)bounds.Width, (cursor.Y - bounds.Y) / (float)bounds.Height);
    }

    [Theory]
    [InlineData(1200, 800)]
    [InlineData(800, 1600)]
    [InlineData(64, 64)]
    public void InitiallyFitsTheWholeMapWithoutChangingItsAspectRatio(int width, int height)
    {
        var view = new MapPreviewViewport(new Point(width, height), Viewport);
        Rectangle image = view.ImageBounds;
        Assert.True(Viewport.Contains(image));
        Assert.InRange(Math.Abs(image.Width / (double)image.Height - width / (double)height), 0, 0.002);
    }

    [Fact]
    public void ZoomKeepsThePointUnderTheCursorStable()
    {
        var view = new MapPreviewViewport(new Point(1200, 800), Viewport);
        var cursor = new Point(350, 260);
        Vector2 before = MapLocation(view, cursor);
        view.ZoomAt(cursor, 3);
        Vector2 after = MapLocation(view, cursor);
        Assert.InRange(Vector2.Distance(before, after), 0, 0.002f);
        Assert.InRange(view.Zoom, 1.199f, 1.201f);
    }

    [Fact]
    public void ZoomOutCanReverseZoomIn()
    {
        var view = new MapPreviewViewport(new Point(1200, 800), Viewport);
        Rectangle initial = view.ImageBounds;
        view.ZoomAt(new Point(350, 260), 6);
        view.ZoomAt(new Point(350, 260), -6);
        Assert.InRange(Math.Abs(view.ImageBounds.X - initial.X), 0, 1);
        Assert.InRange(Math.Abs(view.ImageBounds.Y - initial.Y), 0, 1);
        Assert.InRange(Math.Abs(view.Zoom - 1f), 0, 0.0001f);
    }

    [Fact]
    public void WheelInputCannotMakeTheMapDisappearOrGrowWithoutLimit()
    {
        var view = new MapPreviewViewport(new Point(1200, 800), Viewport);
        view.ZoomAt(Viewport.Center, -300);
        Assert.Equal(MapPreviewViewport.MinimumZoom, view.Zoom);
        Assert.True(view.ImageBounds.Width > 0 && view.ImageBounds.Height > 0);
        view.ZoomAt(Viewport.Center, 300);
        Assert.Equal(MapPreviewViewport.MaximumZoom, view.Zoom);
        Rectangle atLimit = view.ImageBounds;
        view.ZoomAt(new Point(Viewport.Left, Viewport.Top), 3);
        Assert.Equal(atLimit, view.ImageBounds);
    }

    [Theory]
    [InlineData(100000, -100000)]
    [InlineData(-100000, 100000)]
    public void PanningCannotLoseAnEnlargedMapOutsideTheViewport(float x, float y)
    {
        var view = new MapPreviewViewport(new Point(1200, 800), Viewport);
        view.ZoomAt(Viewport.Center, 30);
        view.SetOffset(new Vector2(x, y));
        Assert.True(view.ImageBounds.Contains(Viewport));
    }

    [Fact]
    public void SmallMapsRemainCenteredWhenPanned()
    {
        var view = new MapPreviewViewport(new Point(1200, 800), Viewport);
        view.ZoomAt(Viewport.Center, -12);
        Rectangle initial = view.ImageBounds;
        view.SetOffset(new Vector2(10000, -10000));
        Assert.Equal(initial, view.ImageBounds);
    }

    [Fact]
    public void ResizingPreservesTheViewedMapLocation()
    {
        var view = new MapPreviewViewport(new Point(1200, 800), Viewport);
        view.ZoomAt(Viewport.Center, 9);
        view.SetOffset(new Vector2(100, -50));
        Vector2 before = MapLocation(view, Viewport.Center);
        var resized = new Rectangle(24, 24, 600, 400);
        view.Resize(resized);
        Assert.InRange(Vector2.Distance(before, MapLocation(view, resized.Center)), 0, 0.002f);
    }

    [Fact]
    public void DrawingIsClippedWithoutSamplingOutsideTheTexture()
    {
        var textureSize = new Point(1200, 800);
        var view = new MapPreviewViewport(textureSize, Viewport);
        view.ZoomAt(Viewport.Center, 30);
        view.SetOffset(new Vector2(100000, -100000));
        Assert.True(view.TryGetDrawRectangles(view.ImageBounds, out Rectangle source, out Rectangle destination));
        Assert.Equal(Viewport, destination);
        Assert.True(new Rectangle(0, 0, textureSize.X, textureSize.Y).Contains(source));
        Assert.True(source.Width > 0 && source.Height > 0);
    }

    [Fact]
    public void ResetRestoresTheInitialFitAndCenter()
    {
        var view = new MapPreviewViewport(new Point(1200, 800), Viewport);
        Rectangle initial = view.ImageBounds;
        view.ZoomAt(Viewport.Center, 15);
        view.SetOffset(new Vector2(200, -100));
        view.Reset();
        Assert.Equal(1f, view.Zoom);
        Assert.Equal(initial, view.ImageBounds);
    }
}
