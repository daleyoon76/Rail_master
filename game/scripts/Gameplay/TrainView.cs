using Godot;

namespace RailMaster.Gameplay;

/// <summary>기차 (프로토타입용 사각형). 진행 방향 = +X.</summary>
public partial class TrainView : Node2D
{
    private static readonly Color BodyColor = new(0.25f, 0.45f, 0.85f);
    private static readonly Color CabColor = new(0.95f, 0.85f, 0.40f);

    public void ResetLook()
    {
        Modulate = Colors.White;
    }

    /// <summary>석탄 부족으로 멈춤 (회색).</summary>
    public void Stall()
    {
        Modulate = new Color(0.55f, 0.55f, 0.55f);
    }

    public void Derail()
    {
        Rotation += 0.6f;
        Modulate = new Color(1f, 0.45f, 0.45f);
    }

    public override void _Draw()
    {
        var body = new Rect2(-26, -15, 52, 30);
        DrawRect(body, BodyColor);
        DrawRect(new Rect2(12, -11, 10, 22), CabColor);
        DrawRect(body, Colors.Black, false, 2);
    }
}
