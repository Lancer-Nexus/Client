using LibreLancer.Graphics;

namespace LibreLancer;

public interface IRenderWindow
{
    RenderContext RenderContext { get; }
    bool IsUiThread();
}
