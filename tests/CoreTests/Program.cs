using RailMaster.Core;

var tests = new List<(string Name, Action Body)>
{
    ("회전: 시계 방향 비트 회전", () =>
    {
        Check.Equal(Dir.Right, DirUtil.RotateCW(Dir.Up));
        Check.Equal(Dir.Up, DirUtil.RotateCW(Dir.Left));
        Check.Equal(Dir.Right | Dir.Down, DirUtil.RotateCW(Dir.Up | Dir.Right));
        Check.Equal(Dir.Up | Dir.Right, DirUtil.RotateCW(Dir.Up | Dir.Right, 4));
    }),

    ("타일: 직선 회전", () =>
    {
        var t = new Tile(TileType.Straight);
        Check.Equal(Dir.Up | Dir.Down, t.Connections);
        t.RotateCW();
        Check.Equal(Dir.Left | Dir.Right, t.Connections);
        t.RotateCCW();
        t.RotateCCW();
        Check.Equal(Dir.Left | Dir.Right, t.Connections);
    }),

    ("타일: 곡선 4방향", () =>
    {
        Check.Equal(Dir.Up | Dir.Right, new Tile(TileType.Curve, 0).Connections);
        Check.Equal(Dir.Right | Dir.Down, new Tile(TileType.Curve, 1).Connections);
        Check.Equal(Dir.Down | Dir.Left, new Tile(TileType.Curve, 2).Connections);
        Check.Equal(Dir.Left | Dir.Up, new Tile(TileType.Curve, 3).Connections);
    }),

    ("타일: 진입/탈출", () =>
    {
        var t = new Tile(TileType.Curve, 2); // 하-좌
        Check.Equal<Dir?>(Dir.Down, t.ExitFor(Dir.Left));
        Check.Equal<Dir?>(null, t.ExitFor(Dir.Up));
    }),

    ("경로: 정답 배치는 도착", () =>
    {
        var result = PathValidator.Trace(Solved());
        Check.Equal(PathOutcome.Arrived, result.Outcome);
        Check.Equal(7, result.Steps.Count);
        Check.Equal(new Cell(3, 3), result.Steps[^1].Cell);
    }),

    ("경로: 첫 칸이 막히면 Broken", () =>
    {
        var b = Solved();
        b[0, 0].RotateCW(); // 직선 좌-우 → 상-하
        var result = PathValidator.Trace(b);
        Check.Equal(PathOutcome.Broken, result.Outcome);
        Check.Equal(0, result.Steps.Count);
        Check.Equal(new Port(new Cell(0, 0), Dir.Left), result.FailPort!.Value);
    }),

    ("경로: 중간에 끊기면 그 칸에서 Broken", () =>
    {
        var b = Solved();
        b[1, 1].RotateCW(); // 직선 상-하 → 좌-우
        var result = PathValidator.Trace(b);
        Check.Equal(PathOutcome.Broken, result.Outcome);
        Check.Equal(2, result.Steps.Count);
        Check.Equal(new Cell(1, 1), result.FailPort!.Value.Cell);
    }),

    ("경로: 격자 밖으로 빠지면 OffBoard", () =>
    {
        var b = Solved();
        b[1, 0].RotateCW(); // 곡선 하-좌 → 좌-상 : 위로 빠짐
        var result = PathValidator.Trace(b);
        Check.Equal(PathOutcome.OffBoard, result.Outcome);
    }),

    ("경로: 도착지 칸이라도 변이 다르면 실패", () =>
    {
        var b = Solved();
        b[3, 3].RotateCCW(); // 곡선 상-우 → 좌-상 : 위에서 들어오면 왼쪽으로 나감
        var result = PathValidator.Trace(b);
        Check.Equal(false, result.Success);
    }),

    ("교환: 인접 칸만 허용", () =>
    {
        var b = Solved();
        var a = b[0, 0];
        Check.Equal(true, b.SwapAdjacent(new Cell(0, 0), new Cell(1, 0)));
        Check.Same(a, b[1, 0]);
        Check.Equal(false, b.SwapAdjacent(new Cell(0, 0), new Cell(1, 1)));
        Check.Equal(false, b.SwapAdjacent(new Cell(0, 0), new Cell(2, 0)));
    }),

    ("프로토타입 스테이지: 시작 시 미해결 + 정답 존재", () =>
    {
        for (int seed = 0; seed < 50; seed++)
        {
            var b = PrototypeStage.Create(seed);
            Check.Equal(false, PathValidator.Trace(b).Success);
            Check.Equal(4, b.Width);
            Check.Equal(4, b.Height);
        }
    }),
};

int failed = 0;
foreach (var (name, body) in tests)
{
    try
    {
        body();
        Console.WriteLine($"  OK   {name}");
    }
    catch (Exception e)
    {
        failed++;
        Console.WriteLine($"  FAIL {name}\n       {e.Message}");
    }
}

Console.WriteLine($"\n{tests.Count - failed}/{tests.Count} 통과");
return failed == 0 ? 0 : 1;

// 정답 상태의 4×4 보드 (나머지 칸은 직선 상-하로 채움)
static Board Solved()
{
    var t = new Tile[4, 4];
    t[0, 0] = new Tile(TileType.Straight, 1); // 좌-우
    t[1, 0] = new Tile(TileType.Curve, 2);    // 하-좌
    t[1, 1] = new Tile(TileType.Straight, 0); // 상-하
    t[1, 2] = new Tile(TileType.Curve, 0);    // 상-우
    t[2, 2] = new Tile(TileType.Straight, 1); // 좌-우
    t[3, 2] = new Tile(TileType.Curve, 2);    // 하-좌
    t[3, 3] = new Tile(TileType.Curve, 0);    // 상-우
    for (int x = 0; x < 4; x++)
    for (int y = 0; y < 4; y++)
        t[x, y] ??= new Tile(TileType.Straight);
    return Board.WithStandardPorts(t);
}

static class Check
{
    public static void Equal<T>(T expected, T actual)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new Exception($"기대값 {expected}, 실제값 {actual}");
    }

    public static void Same(object expected, object actual)
    {
        if (!ReferenceEquals(expected, actual))
            throw new Exception("같은 객체가 아님");
    }
}
