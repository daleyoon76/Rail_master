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

    ("석탄: 정답 길이만큼 있으면 도착", () =>
    {
        var b = Solved(coal: 7);
        Check.Equal(PathOutcome.Arrived, PathValidator.Trace(b).Outcome);
    }),

    ("석탄: 남아도 도착", () =>
    {
        Check.Equal(PathOutcome.Arrived, PathValidator.Trace(Solved(coal: 20)).Outcome);
    }),

    ("석탄: 1 부족하면 마지막 칸 직전에 정지", () =>
    {
        var r = PathValidator.Trace(Solved(coal: 6));
        Check.Equal(PathOutcome.OutOfCoal, r.Outcome);
        Check.Equal(6, r.Steps.Count);
    }),

    ("석탄: 끊긴 곳이 먼저면 탈선이 우선", () =>
    {
        var b = Solved(coal: 6);
        b[1, 1].RotateCW();
        Check.Equal(PathOutcome.Broken, PathValidator.Trace(b).Outcome);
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

    ("생성기: 같은 시드면 같은 스테이지", () =>
    {
        var a = StageGenerator.Generate(seed: 42);
        var b = StageGenerator.Generate(seed: 42);
        Check.Equal(a.Solution.Count, b.Solution.Count);
        Check.Equal(5, a.Board.Width); // 기본 크기 5×5
        for (int x = 0; x < a.Board.Width; x++)
        for (int y = 0; y < a.Board.Height; y++)
        {
            Check.Equal(a.Board[x, y].Type, b.Board[x, y].Type);
            Check.Equal(a.Board[x, y].Rotation, b.Board[x, y].Rotation);
        }
    }),

    ("생성기: 여러 크기 × 시드 500개 규칙 검사", () =>
    {
        // 4×4, 3×7은 가짜 선 2개가 구조적으로 거의 불가능 → 개수 보장 검사 제외
        var sizes = new[] { (4, 4, false), (5, 5, true), (6, 6, true), (8, 5, true), (3, 7, false), (10, 10, true) };
        foreach (var (w, h, mustHaveFakes) in sizes)
        for (int seed = 0; seed < 300; seed++)
        {
            var opts = new StageGenOptions { Width = w, Height = h, MinFakes = mustHaveFakes ? 2 : 0 };
            var s = StageGenerator.Generate(opts, seed);
            StageChecks.Verify(s, $"{w}x{h} seed {seed}");
            if (mustHaveFakes && s.Fakes.Count < 2)
                throw new Exception($"[{w}x{h} seed {seed}] 가짜 선 {s.Fakes.Count}개 (2개 이상이어야 함)");
        }
    }),
};

// 생성 통계 (참고용 출력)
foreach (var size in new[] { 5, 6 })
{
    int n = 1000, trapTotal = 0, offBoard = 0, minLen = int.MaxValue, maxLen = 0, lenTotal = 0;
    var trapCountHist = new int[4];
    var fakeCountHist = new int[4];
    var sw = System.Diagnostics.Stopwatch.StartNew();
    for (int seed = 0; seed < n; seed++)
    {
        var s = StageGenerator.Generate(new StageGenOptions { Width = size, Height = size }, seed);
        trapTotal += s.Traps.Count;
        trapCountHist[s.Traps.Count]++;
        fakeCountHist[s.Fakes.Count]++;
        offBoard += s.Traps.Count(t => t.End == TrapEnd.OffBoard);
        minLen = Math.Min(minLen, s.Solution.Count);
        maxLen = Math.Max(maxLen, s.Solution.Count);
        lenTotal += s.Solution.Count;
    }
    Console.WriteLine($"[{size}x{size} 통계, {n}개, 개당 {sw.Elapsed.TotalMilliseconds / n:F2}ms] 정답 길이 {minLen}~{maxLen} (평균 {lenTotal / (double)n:F1})\n" +
                      $"    가짜 0/1/2/3개: {string.Join("/", fakeCountHist)} | 함정 0/1/2/3개: {string.Join("/", trapCountHist)} | 함정 끝 OffBoard {offBoard} / Broken {trapTotal - offBoard}");
}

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

// 정답 상태의 4×4 보드 (나머지 칸은 직선 상-하로 채움). 정답 길이 7칸.
static Board Solved(int? coal = null)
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
    return Board.WithStandardPorts(t, coal);
}

static class StageChecks
{
    static Tile[,] TilesOf(Board b)
    {
        var t = new Tile[b.Width, b.Height];
        for (int x = 0; x < b.Width; x++)
        for (int y = 0; y < b.Height; y++)
            t[x, y] = new Tile(b[x, y].Type, b[x, y].Rotation);
        return t;
    }

    /// <summary>생성된 스테이지가 알고리즘 규칙을 지키는지 검사.</summary>
    public static void Verify(GeneratedStage s, string label)
    {
        var b = s.Board;
        void Fail(string why) => throw new Exception($"[{label}] {why}");

        // 정답 선: 출발 칸 왼쪽 진입 → 도착 칸 오른쪽 탈출, 연속, 중복 없음
        var sol = s.Solution;
        if (sol[0].Cell != new Cell(0, 0) || sol[0].Entry != Dir.Left) Fail("정답 선 시작이 출발지가 아님");
        if (sol[^1].Cell != new Cell(b.Width - 1, b.Height - 1) || sol[^1].Exit != Dir.Right) Fail("정답 선 끝이 도착지가 아님");
        var solCells = new HashSet<Cell>();
        for (int i = 0; i < sol.Count; i++)
        {
            if (!solCells.Add(sol[i].Cell)) Fail("정답 선이 같은 칸을 두 번 지남");
            if (i > 0 && sol[i].Cell != sol[i - 1].Cell + DirUtil.Offset(sol[i - 1].Exit)) Fail("정답 선이 끊김");
            if (b[sol[i].Cell].Type != Tile.TypeFor(sol[i].Entry, sol[i].Exit)) Fail("정답 칸 타일 종류 불일치");
        }

        // 석탄 = 정답 길이, 정답 방향으로 맞추면 도착
        if (b.Coal != sol.Count) Fail($"석탄 {b.Coal} != 정답 길이 {sol.Count}");
        var solved = PathValidator.Trace(s.CreateSolvedBoard());
        if (!solved.Success) Fail("정답 배치로 도착 못함");

        // 가짜 선: 출발~도착 연속, 정답보다 김, 그 방향으로 맞추면 석탄 부족, 서로 다름
        if (s.Fakes.Count > 3) Fail("가짜 선 3개 초과");
        for (int f = 0; f < s.Fakes.Count; f++)
        {
            var fake = s.Fakes[f];
            if (fake.Count <= sol.Count) Fail($"가짜 선({fake.Count})이 정답({sol.Count})보다 안 김");
            if (fake[0].Cell != sol[0].Cell || fake[0].Entry != Dir.Left) Fail("가짜 선 시작이 출발지가 아님");
            if (fake[^1].Cell != sol[^1].Cell || fake[^1].Exit != Dir.Right) Fail("가짜 선 끝이 도착지가 아님");
            var seen = new HashSet<Cell>();
            for (int i = 0; i < fake.Count; i++)
            {
                if (!seen.Add(fake[i].Cell)) Fail("가짜 선이 같은 칸을 두 번 지남");
                if (i > 0 && fake[i].Cell != fake[i - 1].Cell + DirUtil.Offset(fake[i - 1].Exit)) Fail("가짜 선이 끊김");
                if (b[fake[i].Cell].Type != Tile.TypeFor(fake[i].Entry, fake[i].Exit)) Fail("가짜 선 칸 타일 종류 불일치");
            }
            var alongFake = s.CreateBoardAlong(fake);
            var withCoal = PathValidator.Trace(alongFake);
            if (withCoal.Outcome != PathOutcome.OutOfCoal) Fail($"가짜 선이 석탄 부족으로 안 끝남 ({withCoal.Outcome})");
            var noCoal = PathValidator.Trace(new Board(TilesOf(alongFake), b.Start, b.Goal, coal: null));
            if (noCoal.Outcome != PathOutcome.Arrived || noCoal.Steps.Count != fake.Count) Fail("석탄 무제한이면 가짜 선으로 도착해야 함");
            for (int g = 0; g < f; g++)
                if (s.Fakes[g].SequenceEqual(fake)) Fail("가짜 선 중복");
        }

        // 섞인 상태는 미해결 + 정답 칸 절반 이상 틀린 방향
        if (PathValidator.Trace(b).Success) Fail("섞은 상태가 이미 풀려 있음");
        int wrong = sol.Count(st => b[st.Cell].Connections != (st.Entry | st.Exit));
        if (wrong < Math.Ceiling(sol.Count * 0.5)) Fail($"틀린 방향 칸 부족 ({wrong}/{sol.Count})");

        // 함정 선
        if (s.Traps.Count > 3) Fail("함정이 3개 초과");
        var used = new HashSet<Cell>(solCells);
        foreach (var t in s.Traps)
        {
            if (t.Steps.Count is < 2 or > 4) Fail($"함정 길이 {t.Steps.Count}");
            var first = t.Steps[0];
            var feeder = first.Cell + DirUtil.Offset(first.Entry);
            if (!solCells.Contains(feeder)) Fail("함정 시작이 정답 선 옆이 아님");

            for (int i = 0; i < t.Steps.Count; i++)
            {
                var st = t.Steps[i];
                if (!used.Add(st.Cell)) Fail("함정이 다른 선을 침범");
                if (i > 0 && st.Cell != t.Steps[i - 1].Cell + DirUtil.Offset(t.Steps[i - 1].Exit)) Fail("함정 선이 끊김");
                if (b[st.Cell].Type != Tile.TypeFor(st.Entry, st.Exit)) Fail("함정 칸 타일 종류 불일치");
            }

            var last = t.Steps[^1];
            var next = last.Cell + DirUtil.Offset(last.Exit);
            if (t.End == TrapEnd.OffBoard)
            {
                if (b.InBounds(next)) Fail("OffBoard 함정이 격자 안으로 끝남");
                var port = new Port(last.Cell, last.Exit);
                if (port == b.Start || port == b.Goal) Fail("함정이 역으로 빠짐");
            }
            else if (!b.InBounds(next))
            {
                Fail("Broken 함정이 격자 밖으로 끝남");
            }
        }
    }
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
