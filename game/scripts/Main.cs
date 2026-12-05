using System.Linq;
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
        shuffle.Pressed += () =>
        {
            _board.LoadStage(StageGenerator.Generate());
            UpdateStageInfo();
        };
        bar.AddChild(shuffle);

        var lines = new CheckButton { Text = "선 보기", CustomMinimumSize = new Vector2(0, 44) };
        lines.Toggled += on => _board.ShowLines = on;
        bar.AddChild(lines);

        _coal = new Label { VerticalAlignment = VerticalAlignment.Center, CustomMinimumSize = new Vector2(120, 44) };
        _coal.AddThemeFontSizeOverride("font_size", 22);
        _coal.AddThemeColorOverride("font_color", new Color(0.95f, 0.75f, 0.45f));
        bar.AddChild(_coal);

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

        _stageInfo = new Label { Position = new Vector2(24, 650) };
        _stageInfo.AddThemeColorOverride("font_color", new Color(0.55f, 0.58f, 0.62f));
        ui.AddChild(_stageInfo);

        _board.StateChanged += OnStateChanged;
        _board.CoalChanged += OnCoalChanged;
        OnStateChanged(_board.Current);
        OnCoalChanged(_board.CoalLeft);
        UpdateStageInfo();

        // 개발용 실행 인자 (화면 녹화 확인용)
        //   -- --autodepart : 0.3초 뒤 자동 출발
        //   -- --lines      : 선 보기 켜고 시작
        //   -- --seed=N     : 해당 시드로 생성
        //   -- --size=N     : N×N 격자 (기본 5)
        var args = OS.GetCmdlineUserArgs();
        int? argSeed = null, argSize = null;
        foreach (var a in args)
        {
            if (a.StartsWith("--seed=") && int.TryParse(a["--seed=".Length..], out int seed))
                argSeed = seed;
            if (a.StartsWith("--size=") && int.TryParse(a["--size=".Length..], out int size))
                argSize = size;
        }
        if (argSeed is not null || argSize is not null)
        {
            var opts = argSize is { } n ? new StageGenOptions { Width = n, Height = n } : null;
            _board.LoadStage(StageGenerator.Generate(opts, argSeed));
            UpdateStageInfo();
        }
        //   -- --along=solution / --along=fake0 : 해당 선 방향으로 맞춰놓고 시작 (석탄 부족 확인용)
        foreach (var a in args)
        {
            if (!a.StartsWith("--along="))
                continue;
            var s = _board.Stage;
            var which = a["--along=".Length..];
            var line = which == "solution" ? s.Solution
                : which.StartsWith("fake") && int.TryParse(which[4..], out int fi) && fi < s.Fakes.Count ? s.Fakes[fi]
                : null;
            if (line is null)
                continue;
            _board.LoadStage(new GeneratedStage
            {
                Board = s.CreateBoardAlong(line),
                Seed = s.Seed,
                Solution = s.Solution,
                Fakes = s.Fakes,
                Traps = s.Traps,
            });
        }
        if (System.Array.IndexOf(args, "--lines") >= 0)
            lines.ButtonPressed = true;
        if (System.Array.IndexOf(args, "--autodepart") >= 0)
            GetTree().CreateTimer(0.3).Timeout += _board.Depart;
    }

    private Label _stageInfo = null!;
    private Label _coal = null!;

    private void OnCoalChanged(int left) => _coal.Text = $"석탄 {left}";

    private void UpdateStageInfo()
    {
        var s = _board.Stage;
        var fakes = s.Fakes.Count == 0 ? "없음" : string.Join(", ", s.Fakes.Select(f => $"{f.Count}칸"));
        _stageInfo.Text = $"시드 {s.Seed}  |  정답 {s.Solution.Count}칸  |  가짜 선 {s.Fakes.Count}개 ({fakes})  |  함정 {s.Traps.Count}개";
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
            BoardView.State.OutOfCoal => "석탄 부족! 실패 (명성 -3 — 아직 미구현)",
            _ => "",
        };
    }
}
