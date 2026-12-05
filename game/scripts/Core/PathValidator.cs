using System.Collections.Generic;

namespace RailMaster.Core;

/// <summary>기차가 한 칸을 지나가는 정보.</summary>
public readonly record struct PathStep(Cell Cell, Dir Entry, Dir Exit);

public enum PathOutcome
{
    /// <summary>도착지까지 연결됨.</summary>
    Arrived,

    /// <summary>들어간 칸의 레일이 진입 변과 연결되지 않음 → 그 칸 입구에서 탈선.</summary>
    Broken,

    /// <summary>레일이 격자 바깥(도착지 아닌 곳)으로 빠짐 → 탈선.</summary>
    OffBoard,

    /// <summary>석탄이 떨어져서 다음 칸에 못 들어감 → 그 자리에 정지, 실패.</summary>
    OutOfCoal,
}

public sealed class PathResult
{
    public PathOutcome Outcome { get; }

    /// <summary>정상적으로 통과한 칸들 (출발 순서대로).</summary>
    public IReadOnlyList<PathStep> Steps { get; }

    /// <summary>Broken일 때 탈선이 일어난 칸과 진입 변.</summary>
    public Port? FailPort { get; }

    public bool Success => Outcome == PathOutcome.Arrived;

    public PathResult(PathOutcome outcome, IReadOnlyList<PathStep> steps, Port? failPort = null)
    {
        Outcome = outcome;
        Steps = steps;
        FailPort = failPort;
    }
}

public static class PathValidator
{
    /// <summary>출발지부터 레일을 따라가며 도착 여부와 경로를 계산한다.</summary>
    public static PathResult Trace(Board board)
    {
        var steps = new List<PathStep>();
        var cell = board.Start.Cell;
        var entry = board.Start.Side;

        // 타일마다 레일이 하나라 같은 칸을 두 번 지날 수 없지만, 안전장치로 칸 수만큼만 돈다.
        int maxSteps = board.Width * board.Height;
        for (int i = 0; i < maxSteps; i++)
        {
            // 칸에 들어가려면 석탄 1 필요
            if (board.Coal is { } coal && steps.Count >= coal)
                return new PathResult(PathOutcome.OutOfCoal, steps);

            var exit = board[cell].ExitFor(entry);
            if (exit is null)
                return new PathResult(PathOutcome.Broken, steps, new Port(cell, entry));

            steps.Add(new PathStep(cell, entry, exit.Value));

            if (cell == board.Goal.Cell && exit.Value == board.Goal.Side)
                return new PathResult(PathOutcome.Arrived, steps);

            var next = cell + DirUtil.Offset(exit.Value);
            if (!board.InBounds(next))
                return new PathResult(PathOutcome.OffBoard, steps);

            cell = next;
            entry = DirUtil.Opposite(exit.Value);
        }

        return new PathResult(PathOutcome.OffBoard, steps);
    }
}
