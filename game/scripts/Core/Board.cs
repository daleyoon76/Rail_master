using System;

namespace RailMaster.Core;

/// <summary>격자 + 출발지/도착지. 엔진과 무관한 순수 상태.</summary>
public sealed class Board
{
    private readonly Tile[,] _tiles;

    public int Width { get; }
    public int Height { get; }
    public Port Start { get; }
    public Port Goal { get; }

    /// <summary>석탄 양. 타일 1칸에 들어갈 때마다 1 소모. null = 무제한.</summary>
    public int? Coal { get; }

    public Board(Tile[,] tiles, Port start, Port goal, int? coal = null)
    {
        _tiles = tiles;
        Width = tiles.GetLength(0);
        Height = tiles.GetLength(1);
        Start = start;
        Goal = goal;
        Coal = coal;

        if (!InBounds(start.Cell) || !InBounds(goal.Cell))
            throw new ArgumentException("출발지/도착지 칸이 격자 밖에 있음");
    }

    public Tile this[Cell c] => _tiles[c.X, c.Y];
    public Tile this[int x, int y] => _tiles[x, y];

    public bool InBounds(Cell c) => c.X >= 0 && c.Y >= 0 && c.X < Width && c.Y < Height;

    /// <summary>인접한 두 칸의 타일 위치를 교환 (아이템용). 인접하지 않으면 false.</summary>
    public bool SwapAdjacent(Cell a, Cell b)
    {
        if (!InBounds(a) || !InBounds(b) || !a.IsAdjacentTo(b))
            return false;
        (_tiles[a.X, a.Y], _tiles[b.X, b.Y]) = (_tiles[b.X, b.Y], _tiles[a.X, a.Y]);
        return true;
    }

    /// <summary>표준 배치: 출발지 = (0,0) 왼쪽, 도착지 = (W-1,H-1) 오른쪽.</summary>
    public static Board WithStandardPorts(Tile[,] tiles, int? coal = null)
    {
        int w = tiles.GetLength(0), h = tiles.GetLength(1);
        return new Board(tiles, new Port(new Cell(0, 0), Dir.Left), new Port(new Cell(w - 1, h - 1), Dir.Right), coal);
    }

    /// <summary>타일·포트·석탄을 그대로 둔 채 타일 배열만 바꾼 새 보드.</summary>
    public Board WithTiles(Tile[,] tiles) => new(tiles, Start, Goal, Coal);
}
