using System;
using System.Collections.Generic;
using System.Linq;

namespace RailMaster.Core;

/// <summary>스테이지 생성 설정. 난이도 조절은 여기 값으로.</summary>
public sealed class StageGenOptions
{
    public int Width { get; init; } = 4;
    public int Height { get; init; } = 4;

    /// <summary>함정 선 개수 (최소~최대 중 랜덤). 자리가 없으면 더 적게 나올 수 있음.</summary>
    public int MinTraps { get; init; } = 2;
    public int MaxTraps { get; init; } = 3;

    /// <summary>함정 선 길이 (칸 수).</summary>
    public int TrapMinLength { get; init; } = 2;
    public int TrapMaxLength { get; init; } = 4;

    /// <summary>섞은 뒤 정답 선 칸 중 틀린 방향이어야 하는 최소 비율.</summary>
    public double MinWrongRatio { get; init; } = 0.5;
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

/// <summary>생성 결과. Board는 섞인 상태, Solution/Traps는 설계된 선.</summary>
public sealed class GeneratedStage
{
    public required Board Board { get; init; }
    public required int Seed { get; init; }
    public required IReadOnlyList<PathStep> Solution { get; init; }
    public required IReadOnlyList<TrapLine> Traps { get; init; }

    /// <summary>정답 방향으로 맞춘 보드 사본 (테스트·디버그용).</summary>
    public Board CreateSolvedBoard()
    {
        var tiles = new Tile[Board.Width, Board.Height];
        for (int x = 0; x < Board.Width; x++)
        for (int y = 0; y < Board.Height; y++)
            tiles[x, y] = new Tile(Board[x, y].Type, Board[x, y].Rotation);

        foreach (var s in Solution)
        {
            var type = tiles[s.Cell.X, s.Cell.Y].Type;
            tiles[s.Cell.X, s.Cell.Y] = new Tile(type, Tile.RotationFor(type, s.Entry | s.Exit));
        }
        return new Board(tiles, Board.Start, Board.Goal);
    }
}

/// <summary>
/// 스테이지 생성 알고리즘
///  1. 출발지(왼쪽 위 칸의 왼쪽) → 도착지(오른쪽 아래 칸의 오른쪽)를 랜덤한 선으로 잇는다 (길이 제한 없음)
///  2. 정답 선을 침범하지 않고, 탈선으로 끝나는 함정 선을 그린다 (정답 선 바로 옆 칸에서 시작)
///  3. 선을 따라 레일을 깔고, 남은 칸은 랜덤 타일로 채운 뒤, 전부 랜덤 회전
/// </summary>
public static class StageGenerator
{
    private enum Owner { Empty, Solution, Trap }

    public static GeneratedStage Generate(StageGenOptions? options = null, int? seed = null)
    {
        var o = options ?? new StageGenOptions();
        if (o.Width < 1 || o.Height < 1)
            throw new ArgumentException("격자 크기는 1 이상");

        int actualSeed = seed ?? Random.Shared.Next();
        var rng = new Random(actualSeed);

        var start = new Port(new Cell(0, 0), Dir.Left);
        var goal = new Port(new Cell(o.Width - 1, o.Height - 1), Dir.Right);

        var owner = new Owner[o.Width, o.Height];
        var designed = new Dir[o.Width, o.Height]; // 각 칸이 설계상 연결하는 두 변

        // 1. 정답 선
        var solution = BuildSolution(o, rng, start, goal);
        foreach (var s in solution)
        {
            owner[s.Cell.X, s.Cell.Y] = Owner.Solution;
            designed[s.Cell.X, s.Cell.Y] = s.Entry | s.Exit;
        }

        // 2. 함정 선
        var traps = new List<TrapLine>();
        int trapCount = rng.Next(o.MinTraps, o.MaxTraps + 1);
        for (int i = 0; i < trapCount; i++)
        {
            var trap = TryBuildTrap(o, rng, owner, designed, start, goal);
            if (trap is null)
                break; // 더 그을 자리가 없음
            foreach (var s in trap.Steps)
            {
                owner[s.Cell.X, s.Cell.Y] = Owner.Trap;
                designed[s.Cell.X, s.Cell.Y] = s.Entry | s.Exit;
            }
            traps.Add(trap);
        }

        // 3. 레일 배치 (종류 결정) + 남은 칸 랜덤 타일
        var types = new TileType[o.Width, o.Height];
        for (int x = 0; x < o.Width; x++)
        for (int y = 0; y < o.Height; y++)
        {
            types[x, y] = owner[x, y] == Owner.Empty
                ? (rng.Next(2) == 0 ? TileType.Straight : TileType.Curve)
                : TypeOfConnections(designed[x, y]);
        }

        var board = Scramble(o, rng, types, solution, start, goal);

        return new GeneratedStage
        {
            Board = board,
            Seed = actualSeed,
            Solution = solution,
            Traps = traps,
        };
    }

    // ───────────────────────── 1. 정답 선 ─────────────────────────

    private static List<PathStep> BuildSolution(StageGenOptions o, Random rng, Port start, Port goal)
    {
        var used = new bool[o.Width, o.Height];
        var cells = new List<Cell>();

        if (!Walk(start.Cell))
            throw new InvalidOperationException("정답 선 생성 실패"); // 직사각형 격자에선 발생하지 않음

        return ToSteps(cells, start.Side, goal.Side);

        // 랜덤 깊이 우선 탐색. 도착 칸에 닿을 수 없는 방향은 미리 잘라내서 막다른 길로 헤매지 않게 한다.
        bool Walk(Cell c)
        {
            used[c.X, c.Y] = true;
            cells.Add(c);
            if (c == goal.Cell)
                return true;

            foreach (var d in Shuffled(rng, DirUtil.All))
            {
                var n = c + DirUtil.Offset(d);
                if (InBounds(o, n) && !used[n.X, n.Y] && CanReach(o, used, n, goal.Cell) && Walk(n))
                    return true;
            }

            used[c.X, c.Y] = false;
            cells.RemoveAt(cells.Count - 1);
            return false;
        }
    }

    /// <summary>from에서 아직 안 쓴 칸만 밟아서 target까지 갈 수 있는지 (BFS).</summary>
    private static bool CanReach(StageGenOptions o, bool[,] used, Cell from, Cell target)
    {
        var seen = new bool[o.Width, o.Height];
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
                if (InBounds(o, n) && !used[n.X, n.Y] && !seen[n.X, n.Y])
                {
                    seen[n.X, n.Y] = true;
                    queue.Enqueue(n);
                }
            }
        }
        return false;
    }

    // ───────────────────────── 2. 함정 선 ─────────────────────────

    private static TrapLine? TryBuildTrap(StageGenOptions o, Random rng, Owner[,] owner, Dir[,] designed, Port start, Port goal)
    {
        // 정답 선 바로 옆의 빈 칸 = 함정 시작 후보. 진입 변은 정답 선 쪽.
        var candidates = new List<(Cell Cell, Dir Entry)>();
        for (int x = 0; x < o.Width; x++)
        for (int y = 0; y < o.Height; y++)
        {
            if (owner[x, y] != Owner.Empty)
                continue;
            var c = new Cell(x, y);
            foreach (var d in DirUtil.All)
            {
                var n = c + DirUtil.Offset(d);
                if (InBounds(o, n) && owner[n.X, n.Y] == Owner.Solution)
                    candidates.Add((c, d));
            }
        }

        foreach (var (cell, entry) in Shuffled(rng, candidates))
        {
            // 길이·끝 종류를 랜덤 순서로 시도
            var lengths = Shuffled(rng, Enumerable.Range(o.TrapMinLength, Math.Max(0, o.TrapMaxLength - o.TrapMinLength + 1)));
            var ends = Shuffled(rng, new[] { TrapEnd.OffBoard, TrapEnd.Broken });
            foreach (int length in lengths)
            foreach (var end in ends)
            {
                var trap = TryTrapFrom(o, rng, owner, designed, start, goal, cell, entry, length, end);
                if (trap is not null)
                    return trap;
            }
        }
        return null;
    }

    private static TrapLine? TryTrapFrom(
        StageGenOptions o, Random rng, Owner[,] owner, Dir[,] designed, Port start, Port goal,
        Cell first, Dir firstEntry, int length, TrapEnd end)
    {
        var cells = new List<Cell>();
        var inTrap = new HashSet<Cell>();
        Dir lastExit = Dir.None;

        if (!Walk(first, firstEntry))
            return null;

        return new TrapLine(ToSteps(cells, firstEntry, lastExit), end);

        bool Walk(Cell c, Dir entry)
        {
            cells.Add(c);
            inTrap.Add(c);

            if (cells.Count == length)
            {
                var exits = DirUtil.All.Where(d => d != entry && IsValidTrapExit(c, d)).ToList();
                if (exits.Count > 0)
                {
                    lastExit = exits[rng.Next(exits.Count)];
                    return true;
                }
            }
            else
            {
                foreach (var d in Shuffled(rng, DirUtil.All))
                {
                    if (d == entry)
                        continue;
                    var n = c + DirUtil.Offset(d);
                    if (InBounds(o, n) && owner[n.X, n.Y] == Owner.Empty && !inTrap.Contains(n)
                        && Walk(n, DirUtil.Opposite(d)))
                        return true;
                }
            }

            cells.RemoveAt(cells.Count - 1);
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
                return !InBounds(o, n) && port != start && port != goal;
            }

            // Broken: 격자 안 칸으로 향하지만 그 칸이 이쪽으로 이어지지 않음
            if (!InBounds(o, n) || inTrap.Contains(n))
                return false;
            if (owner[n.X, n.Y] == Owner.Empty)
                return true; // 나중에 랜덤 타일로 채워짐 (설계상 연결 없음)
            return (designed[n.X, n.Y] & DirUtil.Opposite(d)) == 0;
        }
    }

    // ───────────────────────── 3. 배치 + 섞기 ─────────────────────────

    private static Board Scramble(StageGenOptions o, Random rng, TileType[,] types, List<PathStep> solution, Port start, Port goal)
    {
        const int maxAttempts = 500;
        Board? board = null;
        for (int attempt = 0; attempt < maxAttempts; attempt++)
        {
            var tiles = new Tile[o.Width, o.Height];
            for (int x = 0; x < o.Width; x++)
            for (int y = 0; y < o.Height; y++)
                tiles[x, y] = new Tile(types[x, y], rng.Next(4));

            board = new Board(tiles, start, goal);

            int wrong = solution.Count(s => board[s.Cell].Connections != (s.Entry | s.Exit));
            bool enoughWrong = wrong >= Math.Ceiling(solution.Count * o.MinWrongRatio);
            if (enoughWrong && !PathValidator.Trace(board).Success)
                return board;
        }
        return board!; // 조건을 못 맞춰도 (사실상 없음) 마지막 배치 사용
    }

    // ───────────────────────── 헬퍼 ─────────────────────────

    private static bool InBounds(StageGenOptions o, Cell c) => c.X >= 0 && c.Y >= 0 && c.X < o.Width && c.Y < o.Height;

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

    private static TileType TypeOfConnections(Dir c) =>
        c == (Dir.Up | Dir.Down) || c == (Dir.Left | Dir.Right) ? TileType.Straight : TileType.Curve;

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
