namespace LibreLancer.Graphics;

public sealed class TextureSlots
{
    public const int Capacity = 10;
    private Texture?[] slots = new Texture[Capacity];
    private RenderContext rc;
    internal TextureSlots(RenderContext rc)
    {
        this.rc = rc;
    }

    public Texture? this[int index]
    {
        get => slots[index];
        set
        {
            slots[index] = value;
            rc.Backend.SetTextureSlot(index, value);
        }
    }
}
