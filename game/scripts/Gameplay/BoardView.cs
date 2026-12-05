using System;
using System.Collections.Generic;
using Godot;
using RailMaster.Core;

namespace RailMaster.Gameplay;

/// <summary>
/// 보드 화면: 타일 그리기, 클릭 회전, 출발 시 기차 이동.
/// 그래픽은 프로토타입용 도형 (아트 들어오면 스프라이트로 교체).
/// </summary>
public partial class BoardView : Node2D
{
    public enum State { Editing, Running, Arrived, Derailed, OutOfCoal }

    private const float MaxCellSize = 110f;
    private const float BaseCellSize = 110f;  // 레일·기차 크기의 기준

    // 화면 배치 (뷰포트 1280×720 기준): 위 버튼줄, 아래 안내 문구를 피해서 격자를 놓을 영역
    private const float AreaTop = 120f;       // 출발역 이름표 자리 포함
    private const float AreaBottom = 640f;
    private const float AreaSideMargin = 40f;

    /// <summary>칸 한 변 크기. 격자 크기에 맞춰 화면에 들어가도록 자동 결정.</summary>
    public float CellSize { get; private set; } = MaxCellSize;
    private float Half => CellSize / 2f;
    private float Gauge => CellSize * 0.1f;   // 레일 간격의 절반
    private const float RotateSpeed = 14f;    // 회전 애니메이션 (rad/s)
    private const float TrainSpeed = 300f;    // px/s

    private static readonly Color TileColor = new(0.23f, 0.26f, 0.30f);
    private static readonly Color TileHover = new(0.30f, 0.34f, 0.40f);
    private static readonly Color RailColor = new(0.80f, 0.82f, 0.86f);
    private static readonly Color SleeperColor = new(0.50f, 0.36f, 0.24f);
    private static readonly Color StartColor = new(0.25f, 0.65f, 0.38f);
    private static readonly Color GoalColor = new(0.85f, 0.55f, 0.20f);

    public event Action<State>? StateChanged;
    public State Current { get; private set; } = State.Editing;

    /// <summary>남은 석탄이 바뀔 때 (출발 전 = 전체 양).</summary>
    public event Action<int>? CoalChanged;
    public int CoalLeft { get; private set; }

    /// <summary>경로 좌표(_route)에서 각 타일이 시작되는 점의 인덱스. 기차가 지나가면 석탄 1 소모.</summary>
    private readonly List<int> _tileStartIndex = new();

    private Board _board = null!;
    private float[,] _angle = null!;
    private float[,] _targetAngle = null!;
    private Cell? _hover;

    private TrainView _train = null!;
    private PathResult? _result;
    private readonly List<Vector2> _route = new();
    private int _routeSeg;
    private float _routeDist;

    public Vector2 BoardPixelSize => new(_board.Width * CellSize, _board.Height * CellSize);

    private GeneratedStage _stage = null!;

    /// <summary>디버그: 설계된 정답 선(초록)·함정 선(빨강) 표시.</summary>
    public bool ShowLines
    {
        get => _showLines;
        set
        {
            _showLines = value;
            QueueRedraw();
        }
    }
    private bool _showLines;

    public GeneratedStage Stage => _stage;

    public override void _Ready()
    {
        _train = new TrainView();
        AddChild(_train);
        LoadStage(StageGenerator.Generate());
    }

    public void LoadStage(GeneratedStage stage)
    {
        _stage = stage;
        var board = stage.Board;
        _board = board;
        FitToScreen();
        _angle = new float[board.Width, board.Height];
        _targetAngle = new float[board.Width, board.Height];
        for (int x = 0; x < board.Width; x++)
        for (int y = 0; y < board.Height; y++)
            _angle[x, y] = _targetAngle[x, y] = board[x, y].Rotation * Mathf.Pi / 2f;

        ResetTrain();
        SetState(State.Editing);
        QueueRedraw();
    }

    /// <summary>'출발' 버튼.</summary>
    public void Depart()
    {
        if (Current != State.Editing)
            return;

        // 회전 애니메이션 중이면 즉시 끝낸다.
        for (int x = 0; x < _board.Width; x++)
        for (int y = 0; y < _board.Height; y++)
            _angle[x, y] = _targetAngle[x, y];
        QueueRedraw();

        _result = PathValidator.Trace(_board);
        BuildRoute(_result);
        _routeSeg = 0;
        _routeDist = 0;
        SetState(State.Running);
    }

    // ───────────────────────── 입력 ─────────────────────────

    public override void _UnhandledInput(InputEvent e)
    {
        if (e is InputEventMouseMotion)
        {
            var cell = CellAtMouse();
            if (cell != _hover)
            {
                _hover = cell;
                QueueRedraw();
            }
            return;
        }

        if (e is not InputEventMouseButton { Pressed: true } mb)
            return;
        if (mb.ButtonIndex is not (MouseButton.Left or MouseButton.Right))
            return;
        if (Current == State.Running)
            return;
        if (CellAtMouse() is not { } c)
            return;

        // 결과 화면에서 타일을 건드리면 다시 배치 모드로.
        if (Current != State.Editing)
        {
            ResetTrain();
            SetState(State.Editing);
        }

        var tile = _board[c];
        if (mb.ButtonIndex == MouseButton.Left)
        {
            tile.RotateCW();
            _targetAngle[c.X, c.Y] += Mathf.Pi / 2f;
        }
        else
        {
            tile.RotateCCW();
            _targetAngle[c.X, c.Y] -= Mathf.Pi / 2f;
        }

        GetViewport().SetInputAsHandled();
        QueueRedraw();
    }

    private Cell? CellAtMouse()
    {
        var p = GetLocalMousePosition();
        var c = new Cell(Mathf.FloorToInt(p.X / CellSize), Mathf.FloorToInt(p.Y / CellSize));
        return _board.InBounds(c) ? c : null;
    }

    // ───────────────────────── 매 프레임 ─────────────────────────

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        bool redraw = false;
        for (int x = 0; x < _board.Width; x++)
        for (int y = 0; y < _board.Height; y++)
        {
            if (_angle[x, y] != _targetAngle[x, y])
            {
                _angle[x, y] = Mathf.MoveToward(_angle[x, y], _targetAngle[x, y], RotateSpeed * dt);
                redraw = true;
            }
        }
        if (redraw)
            QueueRedraw();

        if (Current == State.Running)
            AdvanceTrain(dt);
    }

    private void AdvanceTrain(float dt)
    {
        float remaining = TrainSpeed * dt;
        while (remaining > 0 && _routeSeg < _route.Count - 1)
        {
            float segLen = _route[_routeSeg].DistanceTo(_route[_routeSeg + 1]);
            float left = segLen - _routeDist;
            if (remaining < left)
            {
                _routeDist += remaining;
                remaining = 0;
            }
            else
            {
                remaining -= left;
                _routeSeg++;
                _routeDist = 0;
            }
        }

        // 지나간 타일 시작점 수 = 사용한 석탄
        int used = 0;
        foreach (int idx in _tileStartIndex)
            if (idx <= _routeSeg)
                used++;
        SetCoal(_board.Coal is { } total ? total - used : 0);

        if (_routeSeg >= _route.Count - 1)
        {
            _train.Position = _route[^1];
            switch (_result!.Outcome)
            {
                case PathOutcome.Arrived:
                    SetState(State.Arrived);
                    break;
                case PathOutcome.OutOfCoal:
                    _train.Stall();
                    SetState(State.OutOfCoal);
                    break;
                default:
                    _train.Derail();
                    SetState(State.Derailed);
                    break;
            }
            return;
        }

        var a = _route[_routeSeg];
        var b = _route[_routeSeg + 1];
        float len = a.DistanceTo(b);
        _train.Position = a.Lerp(b, len > 0 ? _routeDist / len : 1f);
        _train.Rotation = (b - a).Angle();
    }

    private void ResetTrain()
    {
        _train.ResetLook();
        _train.Position = StationPos(_board.Start);
        _train.Rotation = (CellCenter(_board.Start.Cell) - StationPos(_board.Start)).Angle();
        _route.Clear();
        _tileStartIndex.Clear();
        _result = null;
        SetCoal(_board.Coal ?? 0);
    }

    private void SetState(State s)
    {
        Current = s;
        StateChanged?.Invoke(s);
    }

    private void SetCoal(int left)
    {
        if (left == CoalLeft)
            return;
        CoalLeft = left;
        CoalChanged?.Invoke(left);
    }

    // ───────────────────────── 경로 → 이동 좌표 ─────────────────────────

    private void BuildRoute(PathResult result)
    {
        _route.Clear();
        _tileStartIndex.Clear();
        _route.Add(StationPos(_board.Start));

        foreach (var step in result.Steps)
            AppendTileSegment(step.Cell, step.Entry, step.Exit);

        switch (result.Outcome)
        {
            case PathOutcome.Arrived:
                _route.Add(StationPos(_board.Goal));
                break;

            case PathOutcome.Broken:
            {
                // 끊긴 칸 입구까지 가서 안쪽으로 조금 밀려 들어가며 탈선.
                var fp = result.FailPort!.Value;
                var entry = CellCenter(fp.Cell) + SideVec(fp.Side);
                AddPoint(entry);
                AddPoint(entry - SideVec(fp.Side) * 0.6f);
                break;
            }

            case PathOutcome.OffBoard:
            {
                var last = result.Steps[^1];
                AddPoint(CellCenter(last.Cell) + SideVec(last.Exit) * 1.6f);
                break;
            }
        }
    }

    private void AppendTileSegment(Cell cell, Dir entry, Dir exit)
    {
        var c = CellCenter(cell);
        var a = c + SideVec(entry);
        var b = c + SideVec(exit);
        AddPoint(a);
        _tileStartIndex.Add(_route.Count - 1);

        if (entry == DirUtil.Opposite(exit))
        {
            AddPoint(b);
            return;
        }

        // 곡선: 두 변이 만나는 모서리를 중심으로 하는 1/4 원호
        var corner = c + SideVec(entry) + SideVec(exit);
        float a0 = (a - corner).Angle();
        float a1 = (b - corner).Angle();
        float d = Mathf.Wrap(a1 - a0, -Mathf.Pi, Mathf.Pi);
        const int n = 12;
        for (int i = 1; i <= n; i++)
            AddPoint(corner + Vector2.FromAngle(a0 + d * i / n) * Half);
    }

    private void AddPoint(Vector2 p)
    {
        if (_route.Count == 0 || _route[^1].DistanceSquaredTo(p) > 0.01f)
            _route.Add(p);
    }

    // ───────────────────────── 좌표 헬퍼 ─────────────────────────

    private Vector2 CellCenter(Cell c) => new((c.X + 0.5f) * CellSize, (c.Y + 0.5f) * CellSize);

    /// <summary>칸 중심에서 해당 변 중점까지의 벡터.</summary>
    private Vector2 SideVec(Dir d) => d switch
    {
        Dir.Up => new Vector2(0, -Half),
        Dir.Right => new Vector2(Half, 0),
        Dir.Down => new Vector2(0, Half),
        Dir.Left => new Vector2(-Half, 0),
        _ => Vector2.Zero,
    };

    /// <summary>역 위치: 붙어 있는 칸에서 바깥으로 한 칸.</summary>
    private Vector2 StationPos(Port p) => CellCenter(p.Cell) + SideVec(p.Side) * 2f;

    /// <summary>격자 크기에 맞춰 칸 크기를 정하고 화면 가운데에 놓는다.</summary>
    private void FitToScreen()
    {
        var viewport = GetViewportRect().Size;
        float areaHeight = AreaBottom - AreaTop;
        float areaWidth = viewport.X - AreaSideMargin * 2;

        // 가로는 양옆 역 자리(각 1칸)까지 포함
        CellSize = Mathf.Min(MaxCellSize, Mathf.Min(areaHeight / _board.Height, areaWidth / (_board.Width + 2)));
        CellSize = Mathf.Floor(CellSize);

        var size = BoardPixelSize;
        Position = new Vector2((viewport.X - size.X) / 2f, AreaTop + (areaHeight - size.Y) / 2f);
        _train.Scale = Vector2.One * (CellSize / BaseCellSize);
    }

    // ───────────────────────── 그리기 ─────────────────────────

    public override void _Draw()
    {
        DrawStationTrack(_board.Start);
        DrawStationTrack(_board.Goal);

        for (int x = 0; x < _board.Width; x++)
        for (int y = 0; y < _board.Height; y++)
        {
            var cell = new Cell(x, y);
            var rect = new Rect2(x * CellSize, y * CellSize, CellSize, CellSize).Grow(-3);
            DrawRect(rect, cell == _hover && Current != State.Running ? TileHover : TileColor);

            DrawSetTransform(CellCenter(cell), _angle[x, y], Vector2.One);
            if (_board[cell].Type == TileType.Straight)
                DrawStraightRail();
            else
                DrawCurveRail();
            DrawSetTransform(Vector2.Zero, 0, Vector2.One);
        }

        DrawStation(_board.Start, StartColor, "출발");
        DrawStation(_board.Goal, GoalColor, "도착");

        if (_showLines)
            DrawDesignLines();
    }

    private static readonly Color SolutionLineColor = new(0.30f, 0.90f, 0.45f, 0.85f);
    private static readonly Color FakeLineColor = new(1.00f, 0.85f, 0.20f, 0.75f);
    private static readonly Color TrapLineColor = new(1.00f, 0.30f, 0.30f, 0.85f);

    /// <summary>생성기가 설계한 선들을 칸 중심을 잇는 선으로 표시. 겹치는 선이 보이게 조금씩 비켜 그린다.</summary>
    private void DrawDesignLines()
    {
        for (int i = 0; i < _stage.Fakes.Count; i++)
        {
            var offset = new Vector2(1, 1) * (7f * (i + 1));
            DrawLineThrough(_stage.Fakes[i], FakeLineColor, StationPos(_board.Start), StationPos(_board.Goal), offset);
        }

        DrawLineThrough(_stage.Solution, SolutionLineColor, StationPos(_board.Start), StationPos(_board.Goal));

        foreach (var trap in _stage.Traps)
        {
            var first = trap.Steps[0];
            var last = trap.Steps[^1];
            var from = CellCenter(first.Cell) + SideVec(first.Entry);
            var end = CellCenter(last.Cell) + SideVec(last.Exit) * (trap.End == TrapEnd.OffBoard ? 1.5f : 1.0f);
            DrawLineThrough(trap.Steps, TrapLineColor, from, end);

            // 끝에 X 표시
            const float k = 9f;
            DrawLine(end + new Vector2(-k, -k), end + new Vector2(k, k), TrapLineColor, 4);
            DrawLine(end + new Vector2(-k, k), end + new Vector2(k, -k), TrapLineColor, 4);
        }
    }

    private void DrawLineThrough(IReadOnlyList<PathStep> steps, Color color, Vector2 from, Vector2 to, Vector2 offset = default)
    {
        var pts = new List<Vector2> { from + offset };
        foreach (var s in steps)
            pts.Add(CellCenter(s.Cell) + offset);
        pts.Add(to + offset);
        DrawPolyline(pts.ToArray(), color, 5, true);
        foreach (var s in steps)
            DrawCircle(CellCenter(s.Cell) + offset, 5, color);
    }

    /// <summary>기본 방향(위-아래) 직선 레일. 원점 = 칸 중심.</summary>
    private void DrawStraightRail()
    {
        for (int i = 0; i < 5; i++)
        {
            float y = -Half + CellSize * (i + 0.5f) / 5f;
            DrawLine(new Vector2(-Gauge - 7, y), new Vector2(Gauge + 7, y), SleeperColor, 6);
        }
        DrawLine(new Vector2(-Gauge, -Half), new Vector2(-Gauge, Half), RailColor, 3);
        DrawLine(new Vector2(Gauge, -Half), new Vector2(Gauge, Half), RailColor, 3);
    }

    /// <summary>기본 방향(위-오른쪽) 곡선 레일. 원점 = 칸 중심.</summary>
    private void DrawCurveRail()
    {
        var corner = new Vector2(Half, -Half);
        const float from = Mathf.Pi / 2f, to = Mathf.Pi;
        for (int i = 0; i < 4; i++)
        {
            var dir = Vector2.FromAngle(from + (to - from) * (i + 0.5f) / 4f);
            DrawLine(corner + dir * (Half - Gauge - 7), corner + dir * (Half + Gauge + 7), SleeperColor, 6);
        }
        DrawArc(corner, Half - Gauge, from, to, 24, RailColor, 3);
        DrawArc(corner, Half + Gauge, from, to, 24, RailColor, 3);
    }

    /// <summary>역과 격자 가장자리 사이의 직선 레일.</summary>
    private void DrawStationTrack(Port p)
    {
        var edge = CellCenter(p.Cell) + SideVec(p.Side);
        var station = StationPos(p);
        var n = (station - edge).Normalized().Orthogonal() * Gauge;
        DrawLine(edge + n, station + n, RailColor, 3);
        DrawLine(edge - n, station - n, RailColor, 3);
    }

    private void DrawStation(Port p, Color color, string label)
    {
        var pos = StationPos(p);
        var size = new Vector2(CellSize * 0.7f, CellSize * 0.5f);
        DrawRect(new Rect2(pos - size / 2, size), color);
        var font = ThemeDB.FallbackFont;
        // 기차가 역 위에 서 있으니 이름은 역 위쪽에 표시
        DrawString(font, pos + new Vector2(-size.X / 2, -size.Y / 2 - 10), label, HorizontalAlignment.Center, size.X, 20, color);
    }
}
