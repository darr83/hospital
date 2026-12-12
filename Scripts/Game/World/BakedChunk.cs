using Godot;

namespace BlueprintHospital.Game.World;

/// <summary>One block of the built map, shown as the picture that was painted of it.</summary>
public partial class BakedChunk : Node2D
{
    private readonly Rect2 _rect;
    private Texture2D? _texture;

    public BakedChunk(Rect2 rect)
    {
        _rect = rect;
        ZIndex = 1;
        TextureFilter = TextureFilterEnum.Linear;
        TextureRepeat = TextureRepeatEnum.Disabled;
        // Pictures painted off screen come back with their colours already multiplied by their transparency.
        Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.PremultAlpha };
    }

    /// <summary>Zoomed well out, the picture is shown through its smaller copies so fine lines do not shimmer; closer in, at full sharpness.</summary>
    public void Distant(bool far) => TextureFilter = far ? TextureFilterEnum.LinearWithMipmaps : TextureFilterEnum.Linear;

    public void Show(Texture2D texture)
    {
        _texture = texture;
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (_texture != null) DrawTextureRect(_texture, _rect, false);
    }
}
