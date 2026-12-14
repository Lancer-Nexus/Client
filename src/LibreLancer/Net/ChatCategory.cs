namespace LibreLancer.Net;

public enum ChatCategory
{
    Local,
    System,
    Console,
    World,
    Region,
    Guild,
    Alliance,
    Party,
    Whisper,
    MAX
}

public static class ChatCategoryExtensions
{
    public static Color4 GetColor(this ChatCategory category)
    {
        switch (category)
        {
            case ChatCategory.Local:
                return Color4.CornflowerBlue;
            case ChatCategory.Console:
                return Color4.Green;
            case ChatCategory.System:
                return Color4.LightBlue;
            case ChatCategory.World:
                return Color4.White;
            case ChatCategory.Region:
                return Color4.CornflowerBlue;
            case ChatCategory.Guild:
                return Color4.LightGreen;
            case ChatCategory.Alliance:
                return Color4.Gold;
            case ChatCategory.Party:
                return Color4.MediumPurple;
            case ChatCategory.Whisper:
                return Color4.LightPink;
            default:
                return Color4.White;
        }
    }
}
