using System;
using Godot;

namespace BlueprintHospital.Game.World;

/// <summary>
/// Top-down camera: WASD or arrow keys and middle-mouse drag to pan, mouse wheel to zoom. Keyboard panning
/// eases in and out and the wheel glides to its new zoom, keeping the spot under the mouse where it is.
/// </summary>
public partial class CameraController : Camera2D
{
    private const float MinZoom = 0.2f, MaxZoom = 3f, PanSpeed = 1000f;
    private float _mapWidth = 4800, _mapHeight = 4800;
    private bool _dragging;
    private Vector2 _velocity;
    private float _zoomTarget = 1;
    private Vector2 _anchorWorld, _anchorScreen;
    private bool _zooming;
    private Vector2 _lastPosition;
    private float _lastZoom = 1;

    /// <summary>Keyboard panning is switched off while a text box has focus.</summary>
    public bool KeyboardEnabled { get; set; } = true;

    public void Configure(float mapWidthPx, float mapHeightPx)
    {
        _mapWidth = mapWidthPx;
        _mapHeight = mapHeightPx;
    }

    public override void _Process(double delta)
    {
        // Anything else that moved the camera (a jump to a room, a loaded game) takes over from a glide in progress.
        if (Position != _lastPosition || !Mathf.IsEqualApprox(Zoom.X, _lastZoom))
        {
            _zooming = false;
            _zoomTarget = Zoom.X;
            _velocity = Vector2.Zero;
        }
        // Capped so a slow frame never throws the view across the map.
        float dt = Math.Min((float)delta, 0.05f);

        var move = Vector2.Zero;
        if (KeyboardEnabled && GetViewport().GuiGetFocusOwner() is not LineEdit)
        {
            if (Input.IsKeyPressed(Key.A) || Input.IsKeyPressed(Key.Left)) move.X -= 1;
            if (Input.IsKeyPressed(Key.D) || Input.IsKeyPressed(Key.Right)) move.X += 1;
            if (Input.IsKeyPressed(Key.W) || Input.IsKeyPressed(Key.Up)) move.Y -= 1;
            if (Input.IsKeyPressed(Key.S) || Input.IsKeyPressed(Key.Down)) move.Y += 1;
        }
        // Speed builds up and dies away over a fraction of a second rather than starting and stopping dead.
        var wanted = move == Vector2.Zero ? Vector2.Zero : move.Normalized() * PanSpeed;
        _velocity = _velocity.Lerp(wanted, 1 - Mathf.Exp(-(move == Vector2.Zero ? 14f : 10f) * dt));
        if (_velocity.LengthSquared() < 1) _velocity = Vector2.Zero;

        if (_zooming)
        {
            float z = Mathf.Lerp(Zoom.X, _zoomTarget, 1 - Mathf.Exp(-16f * dt));
            if (Mathf.Abs(z - _zoomTarget) < 0.002f * _zoomTarget) { z = _zoomTarget; _zooming = false; }
            Zoom = new Vector2(z, z);
            if (move != Vector2.Zero) _anchorWorld += _velocity * dt / z;
            Position = _anchorWorld - _anchorScreen / z;
        }
        else if (_velocity != Vector2.Zero) Position += _velocity * dt / Zoom.X;
        Clamp();
        _lastPosition = Position;
        _lastZoom = Zoom.X;
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (e is InputEventMouseButton mb)
        {
            if (mb.ButtonIndex == MouseButton.Middle) _dragging = mb.Pressed;
            else if (mb.Pressed && mb.ButtonIndex == MouseButton.WheelUp) ZoomAt(1.18f);
            else if (mb.Pressed && mb.ButtonIndex == MouseButton.WheelDown) ZoomAt(1 / 1.18f);
        }
        else if (e is InputEventMouseMotion mm && _dragging)
        {
            // Dragging follows the hand exactly.
            _zooming = false;
            _zoomTarget = Zoom.X;
            Position -= mm.Relative / Zoom.X;
            Clamp();
            _lastPosition = Position;
        }
    }

    /// <summary>Starts a glide to a new zoom that keeps the point under the mouse where it is.</summary>
    private void ZoomAt(float factor)
    {
        _zoomTarget = Mathf.Clamp(_zoomTarget * factor, MinZoom, MaxZoom);
        _anchorScreen = GetViewport().GetMousePosition() - GetViewportRect().Size / 2;
        _anchorWorld = Position + _anchorScreen / Zoom.X;
        _zooming = true;
    }

    public void CentreOn(float tileX, float tileY)
    {
        Position = new Vector2(tileX, tileY) * GameRoot.Tile;
        Clamp();
    }

    private void Clamp()
    {
        Position = new Vector2(Mathf.Clamp(Position.X, 0, _mapWidth), Mathf.Clamp(Position.Y, 0, _mapHeight));
    }
}
