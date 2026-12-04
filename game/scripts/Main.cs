using Godot;
using RailMaster.Core;
using RailMaster.Gameplay;

namespace RailMaster;

/// <summary>
/// 프로토타입 시작 씬: 보드 + 상단 버튼/상태 표시.
/// </summary>
public partial class Main : Node2D
{
    private BoardView _board = null!;
    private Label _status = null!;
    private Button _depart = null!;

    public override void _Ready()
    {
        RenderingServer.SetDefaultClearColor(new Color(0.11f, 0.12f, 0.14f));

        _board = new BoardView();
        AddChild(_board);

        var ui = new CanvasLayer();
        AddChild(ui);

        var bar = new HBoxContainer { Position = new Vector2(24, 20) };
        bar.AddThemeConstantOverride("separation", 12);
        ui.AddChild(bar);

        _depart = new Button { Text = "출발", CustomMinimumSize = new Vector2(110, 44) };
        _depart.Pressed += _board.Depart;
        bar.AddChild(_depart);

        var shuffle = new Button { Text = "새 배치", CustomMinimumSize = new Vector2(110, 44) };
        shuffle.Pressed += () => _board.LoadBoard(PrototypeStage.Create());
        bar.AddChild(shuffle);

        _status = new Label { VerticalAlignment = VerticalAlignment.Center, CustomMinimumSize = new Vector2(0, 44) };
        _status.AddThemeFontSizeOverride("font_size", 22);
        bar.AddChild(_status);

        var help = new Label
        {
            Text = "좌클릭: 시계 방향 회전   /   우클릭: 반시계 방향 회전",
            Position = new Vector2(24, 676),
        };
        help.AddThemeColorOverride("font_color", new Color(0.7f, 0.72f, 0.76f));
        ui.AddChild(help);

        _board.StateChanged += OnStateChanged;
        OnStateChanged(_board.Current);
        CenterBoard();

        // 개발용: `-- --autodepart` 로 실행하면 0.3초 뒤 자동 출발 (화면 녹화 확인용)
        if (System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--autodepart") >= 0)
            GetTree().CreateTimer(0.3).Timeout += _board.Depart;
    }

    private void CenterBoard()
    {
        var viewport = GetViewportRect().Size;
        _board.Position = (viewport - _board.BoardPixelSize) / 2f + new Vector2(0, 20);
    }

    private void OnStateChanged(BoardView.State state)
    {
        _depart.Disabled = state != BoardView.State.Editing;
        _status.Text = state switch
        {
            BoardView.State.Editing => "레일을 돌려서 출발지와 도착지를 이어줘",
            BoardView.State.Running => "운행 중...",
            BoardView.State.Arrived => "도착! 클리어",
            BoardView.State.Derailed => "탈선! 실패 (명성 -3 — 아직 미구현)",
            _ => "",
        };
    }
}
