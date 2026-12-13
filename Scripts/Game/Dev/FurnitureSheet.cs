using System;
using System.Collections.Generic;
using System.Linq;
using BlueprintHospital.Game.World;
using BlueprintHospital.Sim.Data;
using BlueprintHospital.Sim.World;
using Godot;

namespace BlueprintHospital.Game.Dev;

/// <summary>
/// Development aid: a catalogue of every furniture item drawn with the game's own art, laid out in pages
/// far above the plot so the screenshot run can photograph them.
/// </summary>
public partial class FurnitureSheet : Node2D
{
    private const float PageW = 12.3f, PageH = 6.92f, CellW = 2.42f, CellH = 2.26f, OriginX = 4f, OriginY = 4f;
    private const int Cols = 5, Rows = 3;
    private readonly List<FurnitureDefinition> _items;
    private Painter _p = null!;

    public FurnitureSheet(GameDatabase db)
    {
        _items = db.Furniture.Values.OrderBy(f => f.Category).ThenBy(f => f.Name).ToList();
        ZIndex = 50;
    }

    public int Pages => (_items.Count + Cols * Rows - 1) / (Cols * Rows);

    public Vector2 PageCentre(int page) => new(OriginX + PageW / 2, OriginY + page * (PageH + 2) + PageH / 2);

    public override void _Ready() => _p = new Painter(this);

    public override void _Draw()
    {
        _p.Reset();
        for (int page = 0; page < Pages; page++)
        {
            float px = OriginX, py = OriginY + page * (PageH + 2);
            var tile = GameRoot.Tile;
            DrawSetTransformMatrix(Transform2D.Identity);
            DrawRect(new Rect2(px * tile, py * tile, PageW * tile, PageH * tile), new Color("#e3e9ec"));
            for (int i = 0; i < Cols * Rows; i++)
            {
                int index = page * Cols * Rows + i;
                if (index >= _items.Count) break;
                var def = _items[index];
                float cx = px + 0.1f + (i % Cols + 0.5f) * CellW, cy = py + 0.15f + (i / Cols + 0.45f) * CellH;
                var f = new FurnitureInstance { DefId = def.Id, X = 0, Y = 0, Rotation = 0, Quality = "standard" };
                float scale = Math.Min(1f, 1.75f / Math.Max(def.Width, def.Height));
                _p.At(cx, cy - 0.1f, 0, scale, () => _p.At(-def.Width / 2f, -def.Height / 2f, 0, () => FurnitureRenderer.Draw(_p, def, f)));
                _p.Reset();
                _p.Text(def.Name, cx, py + 0.15f + (i / Cols + 0.93f) * CellH, 0.13f, new Color(0, 0, 0, 0.75f));
            }
        }
        _p.Reset();
    }
}
