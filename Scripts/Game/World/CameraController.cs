using Godot;

namespace BlueprintHospital.Game.World;

/// <summary>Top-down camera: WASD or arrow keys and middle-mouse drag to pan, mouse wheel to zoom.</summary>
public partial class CameraController : Camera2D
{
    private const float MinZoom = 0.2f, MaxZoom = 3f, PanSpeed = 900f;
    private float _mapWidth = 4800, _mapHeight = 4800;
    private bool _dragging;

    /// <summary>Keyboard panning is switched off while a text box has focus.</summary>
    public bool KeyboardEnabled { get; set; } = true;

    public void Configure(float mapWidthPx, float mapHeightPx)
    {
        _mapWidth = mapWidthPx;
        _mapHeight = mapHeightPx;
    }

    public override void _Process(double delta)
    {
        if (!KeyboardEnabled || GetViewport().GuiGetFocusOwner() is LineEdit) return;
        var move = Vector2.Zero;
        if (Input.IsKeyPressed(Key.A) || Input.IsKeyPressed(Key.Left)) move.X -= 1;
        if (Input.IsKeyPressed(Key.D) || Input.IsKeyPressed(Key.Right)) move.X += 1;
        if (Input.IsKeyPressed(Key.W) || Input.IsKeyPressed(Key.Up)) move.Y -= 1;
        if (Input.IsKeyPressed(Key.S) || Input.IsKeyPressed(Key.Down)) move.Y += 1;
        if (move != Vector2.Zero)
        {
            Position += move.Normalized() * PanSpeed * (float)delta / Zoom.X;
            Clamp();
        }
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (e is InputEventMouseButton mb)
        {
            if (mb.ButtonIndex == MouseButton.Middle) _dragging = mb.Pressed;
            else if (mb.Pressed && mb.ButtonIndex == MouseButton.WheelUp) ZoomAt(1.15f);
            else if (mb.Pressed && mb.ButtonIndex == MouseButton.WheelDown) ZoomAt(1 / 1.15f);
        }
        else if (e is InputEventMouseMotion mm && _dragging)
        {
            Position -= mm.Relative / Zoom.X;
            Clamp();
        }
    }

    /// <summary>Zooms while keeping the point under the mouse where it is.</summary>
    private void ZoomAt(float factor)
    {
        var before = GetGlobalMousePosition();
        float z = Mathf.Clamp(Zoom.X * factor, MinZoom, MaxZoom);
        Zoom = new Vector2(z, z);
        var after = GetGlobalMousePosition();
        Position += before - after;
        Clamp();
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
