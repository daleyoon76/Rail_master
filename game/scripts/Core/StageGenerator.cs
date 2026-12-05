using System;
using System.Collections.Generic;
using System.Linq;

namespace RailMaster.Core;

/// <summary>스테이지 생성 설정. 난이도 조절은 여기 값으로.</summary>
public sealed class StageGenOptions
{
    /// <summary>기본 5×5. 4×4는 구조적으로 가짜 정답 선을 거의 만들 수 없어서 시작 크기를 5×5로 정함.</summary>
    public int Width { get; init; } = 5;
    public int Height { get; init; } = 5;

    /// <summary>
    /// 가짜 정답 선 개수 (최소~최대 중 랜덤).
    /// 최소 개수를 못 채우면 정답 선부터 다시 뽑는다 (MaxAttempts까지). 그래도 안 되면 가장 많이 나온 결과 사용.
    /// </summary>
    public int MinFakes { get; init; } = 2;
    public int MaxFakes { get; init; } = 3;

    /// <summary>가짜 선 최소 개수를 채우기 위한 정답 선 재생성 한도.</summary>
    public int MaxAttempts { get; init; } = 3000;

    /// <summary>가짜 선은 정답 선보다 최소 몇 칸 길어야 하는지.</summary>
    public int FakeMinExtraLength { get; init; } = 1;

    /// <summary>함정 선 개수 (최소~최대 중 랜덤). 자리가 없으면 더 적게 나올 수 있음.</summary>
    public int MinTraps { get; init; } = 2;
    public int MaxTraps { get; init; } = 3;

    /// <summary>함정 선 길이 (칸 수).</summary>
    public int TrapMinLength { get; init; } = 2;
    public int TrapMaxLength { get; init; } = 4;

    /// <summary>섞은 뒤 정답 선 칸 중 틀린 방향이어야 하는 최소 비율.</summary>
    public double MinWrongRatio { get; init; } = 0.5;

    /// <summary>가짜 선 하나를 찾을 때 탐색 한도 (큰 격자에서 무한정 헤매지 않게).</summary>
    public int FakeSearchBudget { get; init; } = 5000;
}

public enum TrapEnd
{
    /// <summary>격자 바깥으로 빠짐.</summary>
    OffBoard,

    /// <summary>격자 안에서 연결이 끊김.</summary>
    Broken,
}

/// <summary>함정 선: 정답 선 바로 옆 칸에서 시작해서 탈선으로 끝나는 선.</summary>
public sealed record TrapLine(IReadOnlyList<PathStep> Steps, TrapEnd End);

/// <summary>생성 결과. Board는 섞인 상태, 나머지는 설계된 선.</summary>
public sealed class GeneratedStage
{
    public required Board Board { get; init; }
    public required int Seed { get; init; }
    public required IReadOnlyList<PathStep> Solution { get; init; }

    /// <summary>가짜 정답 선: 제대로 이어지지만 정답보다 길어서 석탄이 부족한 선.</summary>
    public required IReadOnlyList<IReadOnlyList<PathStep>> Fakes { get; init; }

    public required IReadOnlyList<TrapLine> Traps { get; init; }

    /// <summary>석탄 양 = 정답 선 칸 수.</summary>
    public int Coal => Board.Coal ?? Solution.Count;

    /// <summary>주어진 선 방향으로 맞춘 보드 사본 (테스트·디버그용). 석탄은 그대로.</summary>
    public Board CreateBoardAlong(IReadOnlyList<PathStep> line)
    {
        var tiles = new Tile[Board.Width, Board.Height];
        for (int x = 0; x < Board.Width; x++)
        for (int y = 0; y < Board.Height; y++)
            tiles[x, y] = new Tile(Board[x, y].Type, Board[x, y].Rotation);

        foreach (var s in line)
        {
            var type = tiles[s.Cell.X, s.Cell.Y].Type;
            tiles[s.Cell.X, s.Cell.Y] = new Tile(type, Tile.RotationFor(type, s.Entry | s.Exit));
        }
        return Board.WithTiles(tiles);
    }

    public Board CreateSolvedBoard() => CreateBoardAlong(Solution);
}

/// <summary>
/// 스테이지 생성 알고리즘
///  1. 출발지(왼쪽 위 칸의 왼쪽) → 도착지(오른쪽 아래 칸의 오른쪽)를 랜덤한 선으로 잇는다 (길이 제한 없음)
///     석탄 = 정답 선 칸 수
///  2. 가짜 정답 선 1~3개: 출발~도착을 제대로 잇지만 정답보다 길어서 석탄이 부족한 선. 다른 선과 겹쳐도 됨
///  3. 함정 선 2~3개: 정답 선 바로 옆 칸에서 시작해 탈선으로 끝나는 선. 정답 선은 침범하지 않음
///  4. 선을 따라 레일을 깔고, 남은 칸은 랜덤 타일로 채운 뒤, 전부 랜덤 회전
///
/// 여러 선이 한 칸을 같이 지나가면 그 칸의 타일 종류(직선/곡선)가 모든 선에 맞아야 한다.
/// (회전만 가능하므로 방향은 선마다 달라도 되지만 종류는 하나)
/// </summary>
public static class StageGenerator
{
    public static GeneratedStage Generate(StageGenOptions? options = null, int? seed = null)
    {
        var o = options ?? new StageGenOptions();
        if (o.Width < 1 || o.Height < 1)
            throw new ArgumentException("격자 크기는 1 이상");

        int actualSeed = seed ?? Random.Shared.Next();
        var rng = new Random(actualSeed);
        int fakeTarget = rng.Next(o.MinFakes, o.MaxFakes + 1);

        // 1~2. 정답 선 + 가짜 정답 선. 가짜 선이 최소 개수에 못 미치면 정답 선부터 다시.
        Context ctx = null!;
        List<PathStep> solution = null!;
        List<IReadOnlyList<PathStep>> fakes = null!;
        (Context ctx, List<PathStep> sol, List<IReadOnlyList<PathStep>> fakes)? best = null;
        for (int attempt = 0; attempt < Math.Max(1, o.MaxAttempts); attempt++)
        {
            ctx = new Context(o, rng);
            solution = BuildSolution(ctx);
            ctx.Claim(solution);
            foreach (var s in solution)
                ctx.IsSolution[s.Cell.X, s.Cell.Y] = true;

            fakes = new List<IReadOnlyList<PathStep>>();
            for (int i = 0; i < fakeTarget; i++)
            {
                var fake = TryBuildFake(ctx, solution.Count + o.FakeMinExtraLength, fakes);
                if (fake is null)
                    break;
                ctx.Claim(fake);
                fakes.Add(fake);
            }

            if (fakes.Count >= o.MinFakes)
            {
                best = null;
                break;
            }
            if (best is null || fakes.Count > best.Value.fakes.Count)
                best = (ctx, solution, fakes);
        }
        if (best is { } b) // 한도 안에 못 채움 → 가장 많이 나온 결과
            (ctx, solution, fakes) = (b.ctx, b.sol, b.fakes);

        // 3. 함정 선
        var traps = new List<TrapLine>();
        int trapCount = rng.Next(o.MinTraps, o.MaxTraps + 1);
        for (int i = 0; i < trapCount; i++)
        {
            var trap = TryBuildTrap(ctx);
            if (trap is null)
                break;
            ctx.Claim(trap.Steps);
            foreach (var s in trap.Steps)
                ctx.IsTrap[s.Cell.X, s.Cell.Y] = true;
            traps.Add(trap);
        }

        // 4. 남은 칸 랜덤 타일 + 섞기
        for (int x = 0; x < o.Width; x++)
        for (int y = 0; y < o.Height; y++)
            ctx.Types[x, y] ??= rng.Next(2) == 0 ? TileType.Straight : TileType.Curve;

        var board = Scramble(ctx, solution);

        return new GeneratedStage
        {
            Board = board,
            Seed = actualSeed,
            Solution = solution,
            Fakes = fakes,
            Traps = traps,
        };
    }

    /// <summary>생성 중 상태.</summary>
    private sealed class Context
    {
        public readonly StageGenOptions O;
        public readonly Random Rng;
        public readonly Port Start;
        public readonly Port Goal;

        /// <summary>칸별 확정된 타일 종류 (아직 어떤 선도 안 지나가면 null).</summary>
        public readonly TileType?[,] Types;

        /// <summary>칸별로 지나가는 모든 선의 연결 변 합집합.</summary>
        public readonly Dir[,] Designed;

        public readonly bool[,] IsSolution;
        public readonly bool[,] IsTrap;

        public Context(StageGenOptions o, Random rng)
        {
            O = o;
            Rng = rng;
            Start = new Port(new Cell(0, 0), Dir.Left);
            Goal = new Port(new Cell(o.Width - 1, o.Height - 1), Dir.Right);
            Types = new TileType?[o.Width, o.Height];
            Designed = new Dir[o.Width, o.Height];
            IsSolution = new bool[o.Width, o.Height];
            IsTrap = new bool[o.Width, o.Height];
        }

        public bool InBounds(Cell c) => c.X >= 0 && c.Y >= 0 && c.X < O.Width && c.Y < O.Height;

        /// <summary>이 칸을 entry→exit로 지나가도 기존 타일 종류와 안 부딪히는지.</summary>
        public bool TypeFits(Cell c, Dir entry, Dir exit) =>
            Types[c.X, c.Y] is not { } t || t == Tile.TypeFor(entry, exit);

        public void Claim(IReadOnlyList<PathStep> line)
        {
            foreach (var s in line)
            {
                Types[s.Cell.X, s.Cell.Y] = Tile.TypeFor(s.Entry, s.Exit);
                Designed[s.Cell.X, s.Cell.Y] |= s.Entry | s.Exit;
            }
        }
    }

    // ───────────────────────── 1. 정답 선 ─────────────────────────

    private static List<PathStep> BuildSolution(Context ctx)
    {
        var used = new bool[ctx.O.Width, ctx.O.Height];
        var cells = new List<Cell>();

        if (!Walk(ctx.Start.Cell))
            throw new InvalidOperationException("정답 선 생성 실패"); // 직사각형 격자에선 발생하지 않음

        return ToSteps(cells, ctx.Start.Side, ctx.Goal.Side);

        // 랜덤 깊이 우선 탐색. 도착 칸에 닿을 수 없는 방향은 미리 잘라내서 막다른 길로 헤매지 않게 한다.
        bool Walk(Cell c)
        {
            used[c.X, c.Y] = true;
            cells.Add(c);
            if (c == ctx.Goal.Cell)
                return true;

            foreach (var d in Shuffled(ctx.Rng, DirUtil.All))
            {
                var n = c + DirUtil.Offset(d);
                if (ctx.InBounds(n) && !used[n.X, n.Y] && CanReach(ctx, used, n, ctx.Goal.Cell) && Walk(n))
                    return true;
            }

            used[c.X, c.Y] = false;
            cells.RemoveAt(cells.Count - 1);
            return false;
        }
    }

    /// <summary>from에서 아직 안 쓴 칸만 밟아서 target까지 갈 수 있는지 (BFS).</summary>
    private static bool CanReach(Context ctx, bool[,] used, Cell from, Cell target)
    {
        var seen = new bool[ctx.O.Width, ctx.O.Height];
        var queue = new Queue<Cell>();
        queue.Enqueue(from);
        seen[from.X, from.Y] = true;
        while (queue.Count > 0)
        {
            var c = queue.Dequeue();
            if (c == target)
                return true;
            foreach (var d in DirUtil.All)
            {
                var n = c + DirUtil.Offset(d);
                if (ctx.InBounds(n) && !used[n.X, n.Y] && !seen[n.X, n.Y])
                {
                    seen[n.X, n.Y] = true;
                    queue.Enqueue(n);
                }
            }
        }
        return false;
    }

    // ───────────────────────── 2. 가짜 정답 선 ─────────────────────────

    /// <summary>출발~도착을 잇는 minLength칸 이상의 선. 이미 깔린 타일 종류와 맞아야 하고, 기존 가짜 선과 달라야 함.</summary>
    private static List<PathStep>? TryBuildFake(Context ctx, int minLength, List<IReadOnlyList<PathStep>> existing)
    {
        var used = new bool[ctx.O.Width, ctx.O.Height];
        var steps = new List<PathStep>();
        int budget = ctx.O.FakeSearchBudget;

        return Walk(ctx.Start.Cell, ctx.Start.Side) ? steps : null;

        bool Walk(Cell c, Dir entry)
        {
            if (--budget < 0)
                return false;

            used[c.X, c.Y] = true;

            if (c == ctx.Goal.Cell)
            {
                var exit = ctx.Goal.Side;
                if (exit != entry && ctx.TypeFits(c, entry, exit))
                {
                    steps.Add(new PathStep(c, entry, exit));
                    if (steps.Count >= minLength && !existing.Any(f => f.SequenceEqual(steps)))
                        return true;
                    steps.RemoveAt(steps.Count - 1);
                }
            }
            else
            {
                foreach (var d in Shuffled(ctx.Rng, DirUtil.All))
                {
                    if (d == entry || !ctx.TypeFits(c, entry, d))
                        continue;
                    var n = c + DirUtil.Offset(d);
                    if (!ctx.InBounds(n) || used[n.X, n.Y] || !CanReach(ctx, used, n, ctx.Goal.Cell))
                        continue;

                    steps.Add(new PathStep(c, entry, d));
                    if (Walk(n, DirUtil.Opposite(d)))
                        return true;
                    steps.RemoveAt(steps.Count - 1);
                    if (budget < 0)
                        break;
                }
            }

            used[c.X, c.Y] = false;
            return false;
        }
    }

    // ───────────────────────── 3. 함정 선 ─────────────────────────

    private static TrapLine? TryBuildTrap(Context ctx)
    {
        // 정답 선 바로 옆의 (정답·함정 아닌) 칸 = 함정 시작 후보. 진입 변은 정답 선 쪽.
        var candidates = new List<(Cell Cell, Dir Entry)>();
        for (int x = 0; x < ctx.O.Width; x++)
        for (int y = 0; y < ctx.O.Height; y++)
        {
            if (ctx.IsSolution[x, y] || ctx.IsTrap[x, y])
                continue;
            var c = new Cell(x, y);
            foreach (var d in DirUtil.All)
            {
                var n = c + DirUtil.Offset(d);
                if (ctx.InBounds(n) && ctx.IsSolution[n.X, n.Y])
                    candidates.Add((c, d));
            }
        }

        var o = ctx.O;
        foreach (var (cell, entry) in Shuffled(ctx.Rng, candidates))
        {
            var lengths = Shuffled(ctx.Rng, Enumerable.Range(o.TrapMinLength, Math.Max(0, o.TrapMaxLength - o.TrapMinLength + 1)));
            var ends = Shuffled(ctx.Rng, new[] { TrapEnd.OffBoard, TrapEnd.Broken });
            foreach (int length in lengths)
            foreach (var end in ends)
            {
                var trap = TryTrapFrom(ctx, cell, entry, length, end);
                if (trap is not null)
                    return trap;
            }
        }
        return null;
    }

    private static TrapLine? TryTrapFrom(Context ctx, Cell first, Dir firstEntry, int length, TrapEnd end)
    {
        var steps = new List<PathStep>();
        var inTrap = new HashSet<Cell>();

        return Walk(first, firstEntry) ? new TrapLine(steps, end) : null;

        bool Walk(Cell c, Dir entry)
        {
            inTrap.Add(c);

            if (steps.Count + 1 == length)
            {
                var exits = DirUtil.All.Where(d => d != entry && ctx.TypeFits(c, entry, d) && IsValidTrapExit(c, d)).ToList();
                if (exits.Count > 0)
                {
                    steps.Add(new PathStep(c, entry, exits[ctx.Rng.Next(exits.Count)]));
                    return true;
                }
            }
            else
            {
                foreach (var d in Shuffled(ctx.Rng, DirUtil.All))
                {
                    if (d == entry || !ctx.TypeFits(c, entry, d))
                        continue;
                    var n = c + DirUtil.Offset(d);
                    if (!ctx.InBounds(n) || ctx.IsSolution[n.X, n.Y] || ctx.IsTrap[n.X, n.Y] || inTrap.Contains(n))
                        continue;

                    steps.Add(new PathStep(c, entry, d));
                    if (Walk(n, DirUtil.Opposite(d)))
                        return true;
                    steps.RemoveAt(steps.Count - 1);
                }
            }

            inTrap.Remove(c);
            return false;
        }

        bool IsValidTrapExit(Cell c, Dir d)
        {
            var n = c + DirUtil.Offset(d);
            if (end == TrapEnd.OffBoard)
            {
                // 격자 밖으로 빠지되, 출발역·도착역 자리는 제외
                var port = new Port(c, d);
                return !ctx.InBounds(n) && port != ctx.Start && port != ctx.Goal;
            }

            // Broken: 격자 안 칸으로 향하지만, 그 칸을 지나는 어떤 선도 이쪽 변을 쓰지 않음
            if (!ctx.InBounds(n) || inTrap.Contains(n))
                return false;
            return (ctx.Designed[n.X, n.Y] & DirUtil.Opposite(d)) == 0;
        }
    }

    // ───────────────────────── 4. 섞기 ─────────────────────────

    private static Board Scramble(Context ctx, List<PathStep> solution)
    {
        const int maxAttempts = 500;
        var o = ctx.O;
        Board? board = null;
        for (int attempt = 0; attempt < maxAttempts; attempt++)
        {
            var tiles = new Tile[o.Width, o.Height];
            for (int x = 0; x < o.Width; x++)
            for (int y = 0; y < o.Height; y++)
                tiles[x, y] = new Tile(ctx.Types[x, y]!.Value, ctx.Rng.Next(4));

            board = new Board(tiles, ctx.Start, ctx.Goal, coal: solution.Count);

            int wrong = solution.Count(s => board[s.Cell].Connections != (s.Entry | s.Exit));
            bool enoughWrong = wrong >= Math.Ceiling(solution.Count * o.MinWrongRatio);
            if (enoughWrong && !PathValidator.Trace(board).Success)
                return board;
        }
        return board!; // 조건을 못 맞춰도 (사실상 없음) 마지막 배치 사용
    }

    // ───────────────────────── 헬퍼 ─────────────────────────

    private static Dir DirBetween(Cell from, Cell to)
    {
        foreach (var d in DirUtil.All)
            if (from + DirUtil.Offset(d) == to)
                return d;
        throw new ArgumentException("인접한 칸이 아님");
    }

    private static List<PathStep> ToSteps(List<Cell> cells, Dir firstEntry, Dir lastExit)
    {
        var steps = new List<PathStep>(cells.Count);
        var entry = firstEntry;
        for (int i = 0; i < cells.Count; i++)
        {
            var exit = i < cells.Count - 1 ? DirBetween(cells[i], cells[i + 1]) : lastExit;
            steps.Add(new PathStep(cells[i], entry, exit));
            entry = DirUtil.Opposite(exit);
        }
        return steps;
    }

    private static List<T> Shuffled<T>(Random rng, IEnumerable<T> items)
    {
        var list = items.ToList();
        for (int i = list.Count - 1; i > 0; i--)
        {
            int j = rng.Next(i + 1);
            (list[i], list[j]) = (list[j], list[i]);
        }
        return list;
    }
}
