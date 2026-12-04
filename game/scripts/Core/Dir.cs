using System;

namespace RailMaster.Core;

/// <summary>
/// 타일의 변(방향). 비트마스크로 조합해서 "이 타일이 어느 변끼리 연결돼 있는지"를 표현한다.
/// 화면 좌표 기준 (y가 아래로 증가).
/// </summary>
[Flags]
public enum Dir
{
    None = 0,
    Up = 1,
    Right = 2,
    Down = 4,
    Left = 8,
}

public static class DirUtil
{
    public static readonly Dir[] All = { Dir.Up, Dir.Right, Dir.Down, Dir.Left };

    public static Dir Opposite(Dir d) => d switch
    {
        Dir.Up => Dir.Down,
        Dir.Down => Dir.Up,
        Dir.Left => Dir.Right,
        Dir.Right => Dir.Left,
        _ => Dir.None,
    };

    /// <summary>마스크 전체를 시계 방향으로 90° 회전 (Up→Right→Down→Left→Up).</summary>
    public static Dir RotateCW(Dir mask)
    {
        int m = (int)mask;
        return (Dir)(((m << 1) | (m >> 3)) & 0b1111);
    }

    public static Dir RotateCW(Dir mask, int times)
    {
        times = ((times % 4) + 4) % 4;
        for (int i = 0; i < times; i++)
            mask = RotateCW(mask);
        return mask;
    }

    /// <summary>해당 방향으로 한 칸 이동할 때의 좌표 변화량.</summary>
    public static Cell Offset(Dir d) => d switch
    {
        Dir.Up => new Cell(0, -1),
        Dir.Down => new Cell(0, 1),
        Dir.Left => new Cell(-1, 0),
        Dir.Right => new Cell(1, 0),
        _ => new Cell(0, 0),
    };
}

/// <summary>격자 칸 좌표. (0,0)이 왼쪽 위.</summary>
public readonly record struct Cell(int X, int Y)
{
    public static Cell operator +(Cell a, Cell b) => new(a.X + b.X, a.Y + b.Y);

    public bool IsAdjacentTo(Cell other) =>
        Math.Abs(X - other.X) + Math.Abs(Y - other.Y) == 1;
}

/// <summary>칸의 한 변. 출발지/도착지가 어느 칸의 어느 변에 붙어 있는지 표현.</summary>
public readonly record struct Port(Cell Cell, Dir Side);
